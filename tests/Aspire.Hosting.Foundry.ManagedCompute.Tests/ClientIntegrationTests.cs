using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Aspire.Hosting.Foundry.ManagedCompute.Tests;

/// <summary>Spike S12: the stock Aspire OpenAI client integration consumes the deployment's connection string.</summary>
public class ClientIntegrationTests
{
    [Fact]
    public void AzureOpenAIClientBindsChatClientToDeploymentName()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new());

        // Same shape the AppHost injects: the Foundry account's connection string plus ";Deployment={name}".
        builder.Configuration["ConnectionStrings:chat"] =
            "Endpoint=https://example.cognitiveservices.azure.com/;EndpointAIInference=https://example.services.ai.azure.com/models;Deployment=gemma";
        builder.AddAzureOpenAIClient("chat").AddChatClient();

        using var host = builder.Build();
        var metadata = host.Services.GetRequiredService<IChatClient>().GetService<ChatClientMetadata>();

        Assert.NotNull(metadata);
        Assert.Equal("gemma", metadata.DefaultModelId);
        Assert.Equal("example.cognitiveservices.azure.com", metadata.ProviderUri?.Host);
    }
}
