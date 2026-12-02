using Aspire.Hosting.Foundry;

namespace Aspire.Hosting.Foundry.ManagedCompute.Tests;

public class CatalogTests
{
    private static FoundryManagedComputeModel Model(params string[] templates) => new()
    {
        Name = "org--my.model-7b",
        Version = "1",
        DeploymentTemplates = templates.Select(t => FoundryManagedComputeDeploymentTemplate.FromName(t)!).ToList(),
        DefaultDeploymentTemplate = templates[0],
    };

    [Fact]
    public void ResolvesDefaultExactAndSuffix()
    {
        var model = Model("org--my-model-7b--32k-nvidia-a100", "org--my-model-7b--32k-nvidia-h100");

        Assert.Equal("org--my-model-7b--32k-nvidia-a100", model.ResolveDeploymentTemplate().Name);
        Assert.Equal("org--my-model-7b--32k-nvidia-h100", model.ResolveDeploymentTemplate("org--my-model-7b--32k-nvidia-h100").Name);
        Assert.Equal("org--my-model-7b--32k-nvidia-h100", model.ResolveDeploymentTemplate("32k-nvidia-h100").Name);
    }

    [Fact]
    public void AmbiguousSuffixListsMatches()
    {
        var model = Model("org--my-model-7b--a--nvidia-a100", "org--my-model-7b--b--nvidia-a100");

        var ex = Assert.Throws<InvalidOperationException>(() => model.ResolveDeploymentTemplate("nvidia-a100"));
        Assert.Contains("ambiguous", ex.Message);
        Assert.Contains("--a--nvidia-a100", ex.Message);
        Assert.Contains("--b--nvidia-a100", ex.Message);
    }

    [Fact]
    public void MissingDefaultExplains()
    {
        var model = new FoundryManagedComputeModel { Name = "m", Version = "1" };

        var ex = Assert.Throws<InvalidOperationException>(() => model.ResolveDeploymentTemplate());
        Assert.Contains("WithDeploymentTemplate", ex.Message);
    }

    [Theory]
    [InlineData("m--256k-nvidia-a100", "A100_80GB", 1)]
    [InlineData("m--128k-nvidia-2xa100", "A100_80GB", 2)]
    [InlineData("m--64k-nvidia-h100", "H100_80GB", 1)]
    [InlineData("m--256k-nvidia-h200", "H200_141GB", 1)]
    [InlineData("m--64k-amd-mi300x", "MI300_192GB", 1)]
    [InlineData("m--a100", "A100_80GB", 1)]
    public void InfersAcceleratorFromTemplateName(string name, string accelerator, int count)
    {
        var t = FoundryManagedComputeDeploymentTemplate.FromName(name);

        Assert.NotNull(t);
        Assert.Equal(accelerator, t.AcceleratorType);
        Assert.Equal(count, t.AcceleratorCount);
        Assert.Equal($"azureml://registries/azure-huggingface/deploymenttemplates/{name}/labels/latest", t.Uri);
    }

    [Theory]
    [InlineData("m--cpu")]
    [InlineData("m--nvidia")]
    [InlineData("m--16k-nvidia-t4")]
    public void UnknownHardwareIsNotInferred(string name)
        => Assert.Null(FoundryManagedComputeDeploymentTemplate.FromName(name));

    [Fact]
    public void RegistryNameFromHubId()
        => Assert.Equal("google--gemma-4-26b-a4b-it", FoundryManagedComputeModel.GetRegistryModelName("google/gemma-4-26B-A4B-it"));

    [Theory]
    [InlineData("google/gemma-4-26B-A4B-it")]
    [InlineData("Qwen/Qwen3.8-27B")]
    [InlineData("openai/gpt-oss-20b")]
    [InlineData("ibm-granite/granite-4.2-30b")]
    public void ShortlistedModelsAreInTheCatalogWithAnA100Template(string hubId)
    {
        var model = FoundryManagedComputeModel.HuggingFace.Find(hubId);

        Assert.NotNull(model);
        Assert.Equal(FoundryManagedComputeModel.GetRegistryModelName(hubId), model.Name);
        Assert.Contains(model.DeploymentTemplates, t => t.AcceleratorType == "A100_80GB" && t.AcceleratorCount == 1);
        Assert.Equal("A100_80GB", model.ResolveDeploymentTemplate().AcceleratorType);
    }

    [Fact]
    public void GeneratedDefaultsAreResolvable()
    {
        Assert.NotEmpty(FoundryManagedComputeModel.HuggingFace.All);
        foreach (var model in FoundryManagedComputeModel.HuggingFace.All)
        {
            Assert.Contains(model.DeploymentTemplates, t => t.Name == model.ResolveDeploymentTemplate().Name);
        }
    }
}
