// The "before": a Foundry managed compute deployment with stock Aspire and no extra packages.
// Azure.Provisioning has no typed class for accounts/managedComputeDeployments, so this AppHost declares a minimal
// one (ManagedComputeDeployment.cs) and adds it to the Foundry account's Bicep with ConfigureInfrastructure.
// Compare with samples/AIChatWeb, where the prototype library makes this a single AddManagedComputeDeployment call.
using Azure.Provisioning.CognitiveServices;
using Microsoft.Extensions.Configuration;

var builder = DistributedApplication.CreateBuilder(args);

// The model and template IDs below are copied by hand from the Foundry catalog (or `hf azure` recipes).
const string DeploymentName = "chat";
const string Model = "azureml://registries/azure-huggingface/models/google--gemma-4-26b-a4b-it/versions/7";
const string Template = "azureml://registries/azure-huggingface/deploymenttemplates/google--gemma-4-26b-a4b-it--256k-nvidia-a100/labels/latest";
const string Accelerator = "A100_80GB";

var foundry = builder.AddFoundry("foundry");

// GPU deployments are billed per hour while they exist. Opt in with:
//   dotnet user-secrets set ManagedCompute:AllowGpuDeployment true
if (builder.Configuration.GetValue<bool>("ManagedCompute:AllowGpuDeployment"))
{
    foundry.ConfigureInfrastructure(infra =>
    {
        var account = infra.GetProvisionableResources().OfType<CognitiveServicesAccount>().Single();

        infra.Add(new ManagedComputeDeployment("chat")
        {
            Parent = account,
            Name = DeploymentName,
            Sku = new CognitiveServicesSku { Name = "GlobalManagedCompute", Capacity = 1 },
            Model = Model,
            DeploymentTemplate = Template,
            AcceleratorType = Accelerator,
        });
    });
}

// No typed child resource means no connection string, health check, role assignment, or WaitFor for the deployment.
// A consumer must reference the account and learn the deployment name out of band, for example:
//   builder.AddProject<Projects.MyApp>("app").WithReference(foundry).WithEnvironment("ChatDeployment", DeploymentName);
builder.Build().Run();
