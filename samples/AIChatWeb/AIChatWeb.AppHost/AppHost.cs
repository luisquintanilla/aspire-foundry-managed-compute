using Microsoft.Extensions.Configuration;
using Aspire.Hosting.Foundry;

var builder = DistributedApplication.CreateBuilder(args);

// Azure settings (subscription, location, resource group) come from user secrets or environment variables, never
// committed files. See README.md and https://aspire.dev/integrations/cloud/azure/local-provisioning/.
var foundry = builder.AddFoundry("foundry");

// Managed compute runs on dedicated GPUs billed per hour while the deployment exists, even when idle. It is opt-in:
//   dotnet user-secrets set ManagedCompute:AllowGpuDeployment true
// Without the opt-in, "chat" is a standard serverless (pay-per-token) deployment so the app still runs.
var managedCompute = builder.Configuration.GetSection("ManagedCompute");
IResourceBuilder<IResourceWithConnectionString> chat;
if (managedCompute.GetValue<bool>("AllowGpuDeployment"))
{
    var modelId = managedCompute["ChatModel"] ?? "google/gemma-4-26B-A4B-it";
    var model = FoundryManagedComputeModel.HuggingFace.Find(modelId)
        ?? throw new InvalidOperationException($"'{modelId}' is not in the generated managed compute catalog (ManagedCompute:ChatModel).");

    var deployment = foundry.AddManagedComputeDeployment("chat", model);
    if (managedCompute["ChatTemplate"] is { Length: > 0 } template)
    {
        deployment.WithDeploymentTemplate(template);
    }

    chat = deployment;
}
else
{
    chat = foundry.AddDeployment("chat", FoundryModel.OpenAI.Gpt4oMini)
        .WithProperties(d => d.SkuCapacity = 50);
}

// Aspire's default capacity (1K tokens/minute, 1 request per 10 seconds) is too low for document ingestion.
// Serverless capacity is a rate limit, not a reservation: usage is still billed per token.
var embeddings = foundry.AddDeployment("embeddings", FoundryModel.OpenAI.TextEmbedding3Small)
    .WithProperties(d => d.SkuCapacity = 50);

var markitdown = builder.AddContainer("markitdown", "mcp/markitdown")
    .WithArgs("--http", "--host", "0.0.0.0", "--port", "3001")
    .WithHttpEndpoint(targetPort: 3001, name: "http");

var webApp = builder.AddDotnetProject("aichatweb-app", "../AIChatWeb.Web/AIChatWeb.Web.csproj");
webApp
    .WithReference(chat)
    .WithReference(embeddings)
    .WaitFor(chat)
    .WaitFor(embeddings);
webApp
    .WithEnvironment("MARKITDOWN_MCP_URL", markitdown.GetEndpoint("http"));

builder.Build().Run();
