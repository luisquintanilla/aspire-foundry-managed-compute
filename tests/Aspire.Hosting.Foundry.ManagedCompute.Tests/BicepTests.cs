using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Aspire.Hosting.Foundry;

namespace Aspire.Hosting.Foundry.ManagedCompute.Tests;

public class BicepTests
{
    [Fact]
    public async Task EmitsManagedComputeDeploymentModule()
    {
        var builder = TestApp.CreatePublishBuilder();
        var foundry = builder.AddFoundry("foundry");
        var chat = foundry.AddManagedComputeDeployment("chat", FoundryManagedComputeModel.HuggingFace.Google.Gemma4_26B_A4B_It);

        var bicep = await TestApp.GetBicepAsync(builder, chat.Resource);

        Assert.Contains("resource foundry 'Microsoft.CognitiveServices/accounts@", bicep);
        Assert.Contains("existing = {", bicep);
        Assert.Contains("name: foundry_outputs_name", bicep);
        Assert.Contains("resource chat 'Microsoft.CognitiveServices/accounts/managedComputeDeployments@2026-11-01'", bicep);
        Assert.Contains("parent: foundry", bicep);
        Assert.Contains("name: 'chat'", bicep);
        Assert.Contains("name: 'GlobalManagedCompute'", bicep);
        Assert.Contains("capacity: 1", bicep);
        Assert.Contains("model: 'azureml://registries/azure-huggingface/models/google--gemma-4-26b-a4b-it/versions/7'", bicep);
        Assert.Contains("deploymentTemplate: 'azureml://registries/azure-huggingface/deploymenttemplates/google--gemma-4-26b-a4b-it--256k-nvidia-a100/labels/latest'", bicep);
        Assert.Contains("acceleratorType: 'A100_80GB'", bicep);
        Assert.Contains("versionUpgradeOption: 'OnceNewDefaultVersionAvailable'", bicep);
        Assert.Contains("output name string = 'chat'", bicep);
        Assert.Contains("output resourceId string = chat.id", bicep);

        // Regression (Phase B e2e): Aspire's run-mode drift probe reads a cached "id" output and throws for this
        // child type, which the resource provider doesn't list, so a second run failed to provision.
        Assert.DoesNotContain("output id ", bicep);
    }

    [Fact]
    public async Task HonorsTemplateInstancesNameAndAcceleratorOverrides()
    {
        var builder = TestApp.CreatePublishBuilder();
        var foundry = builder.AddFoundry("foundry");
        var chat = foundry.AddManagedComputeDeployment("chat", FoundryManagedComputeModel.HuggingFace.Google.Gemma4_26B_A4B_It)
            .WithDeploymentTemplate("256k-nvidia-h100")
            .WithInstances(2)
            .WithDeploymentName("gemma_4")
            .WithProperties(r => r.AcceleratorType = "H100_80GB_custom");

        var bicep = await TestApp.GetBicepAsync(builder, chat.Resource);

        Assert.Contains("name: 'gemma_4'", bicep);
        Assert.Contains("capacity: 2", bicep);
        Assert.Contains("deploymenttemplates/google--gemma-4-26b-a4b-it--256k-nvidia-h100/labels/latest'", bicep);
        Assert.Contains("acceleratorType: 'H100_80GB_custom'", bicep);
    }

    [Fact]
    public async Task EscapeHatchOverloadInfersAccelerator()
    {
        var builder = TestApp.CreatePublishBuilder();
        var foundry = builder.AddFoundry("foundry");
        var chat = foundry.AddManagedComputeDeployment(
            "granite", "ibm-granite/granite-4.2-30b", "3", "ibm-granite--granite-4-2-30b--128k-nvidia-2xa100");

        var bicep = await TestApp.GetBicepAsync(builder, chat.Resource);

        Assert.Contains("model: 'azureml://registries/azure-huggingface/models/ibm-granite--granite-4.2-30b/versions/3'", bicep);
        Assert.Contains("acceleratorType: 'A100_80GB'", bicep);
    }

    [Fact]
    public async Task ExistingDeploymentIsReferencedNotCreated()
    {
        var builder = TestApp.CreatePublishBuilder();
        var foundry = builder.AddFoundry("foundry");
        var chat = foundry.AddManagedComputeDeployment("chat", FoundryManagedComputeModel.HuggingFace.Openai.GptOss20b)
            .PublishAsExisting("existing-deployment", resourceGroup: null);

        var bicep = await TestApp.GetBicepAsync(builder, chat.Resource);

        Assert.Contains("resource chat 'Microsoft.CognitiveServices/accounts/managedComputeDeployments@2026-11-01' existing = {", bicep);
        Assert.Contains("name: 'existing-deployment'", bicep);
        Assert.DoesNotContain("GlobalManagedCompute", bicep);
    }

    [Fact]
    public async Task StandardDeploymentsStayInTheAccountModule()
    {
        var builder = TestApp.CreatePublishBuilder();
        var foundry = builder.AddFoundry("foundry");
        foundry.AddDeployment("embeddings", "text-embedding-3-small", "1", "OpenAI");
        var chat = foundry.AddManagedComputeDeployment("chat", FoundryManagedComputeModel.HuggingFace.Openai.GptOss20b);

        var accountBicep = await TestApp.GetBicepAsync(builder, foundry.Resource);
        var chatBicep = await TestApp.GetBicepAsync(builder, chat.Resource);

        Assert.Contains("text-embedding-3-small", accountBicep);
        Assert.DoesNotContain("managedComputeDeployments", accountBicep);
        Assert.DoesNotContain("text-embedding-3-small", chatBicep);
    }
}
