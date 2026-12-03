using Microsoft.Extensions.DependencyInjection;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Aspire.Hosting.Foundry;

namespace Aspire.Hosting.Foundry.ManagedCompute.Tests;

public class ResourceTests
{
    private static readonly FoundryManagedComputeModel Gemma = FoundryManagedComputeModel.HuggingFace.Google.Gemma4_26B_A4B_It;

    [Fact]
    public async Task ConnectionStringMatchesStandardFoundryDeployments()
    {
        var builder = TestApp.CreatePublishBuilder();
        var foundry = builder.AddFoundry("foundry");
        var chat = foundry.AddManagedComputeDeployment("chat", Gemma).WithDeploymentName("gemma");
        var embeddings = foundry.AddDeployment("embeddings", "text-embedding-3-small", "1", "OpenAI");

        var expected = embeddings.Resource.ConnectionStringExpression.ValueExpression.Replace("embeddings", "gemma");
        Assert.Equal(expected, chat.Resource.ConnectionStringExpression.ValueExpression);
        Assert.EndsWith(";Deployment=gemma", chat.Resource.ConnectionStringExpression.ValueExpression);
    }

    [Fact]
    public void ConnectionPropertiesIncludeParentAndModel()
    {
        var builder = TestApp.CreatePublishBuilder();
        var chat = builder.AddFoundry("foundry").AddManagedComputeDeployment("chat", Gemma);

        var props = ((IResourceWithConnectionString)chat.Resource).GetConnectionProperties()
            .ToDictionary(p => p.Key, p => p.Value.ValueExpression);

        Assert.Equal("chat", props["ModelName"]);
        Assert.Equal("chat", props["Deployment"]);
        Assert.Equal("HuggingFace", props["Format"]);
        Assert.Equal("7", props["Version"]);
        Assert.Contains("Uri", props.Keys);
        Assert.EndsWith("openai/v1", props["OpenAIBaseUri"]);
        Assert.Contains("{foundry.outputs.aiFoundryApiEndpoint}", props["OpenAIBaseUri"]);
    }

    [Fact]
    public void ThrowsForFoundryLocal()
    {
        var builder = TestApp.CreateRunBuilder();
        var foundry = builder.AddFoundry("foundry").RunAsFoundryLocal();

        var ex = Assert.Throws<InvalidOperationException>(() => foundry.AddManagedComputeDeployment("chat", Gemma));
        Assert.Contains("RunAsFoundryLocal", ex.Message);
    }

    [Theory]
    [InlineData("a")]
    [InlineData("has space")]
    [InlineData("has.dot")]
    public void RejectsInvalidDeploymentNames(string name)
    {
        var builder = TestApp.CreatePublishBuilder();
        var chat = builder.AddFoundry("foundry").AddManagedComputeDeployment("chat", Gemma);

        Assert.Throws<ArgumentException>(() => chat.WithDeploymentName(name));
    }

    [Fact]
    public void RejectsInvalidInstances()
    {
        var builder = TestApp.CreatePublishBuilder();
        var chat = builder.AddFoundry("foundry").AddManagedComputeDeployment("chat", Gemma);

        Assert.Throws<ArgumentOutOfRangeException>(() => chat.WithInstances(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => chat.WithProperties(r => r.Instances = -1));
    }

    [Fact]
    public void UnknownTemplateFailsFastWithOptions()
    {
        var builder = TestApp.CreatePublishBuilder();
        var chat = builder.AddFoundry("foundry").AddManagedComputeDeployment("chat", Gemma);

        var ex = Assert.Throws<InvalidOperationException>(() => chat.WithDeploymentTemplate("8k-nvidia-a10"));
        Assert.Contains("256k-nvidia-a100", ex.Message);
    }

    [Fact]
    public void EscapeHatchRequiresAcceleratorWhenItCannotBeInferred()
    {
        var builder = TestApp.CreatePublishBuilder();
        var foundry = builder.AddFoundry("foundry");

        Assert.Throws<ArgumentException>(() => foundry.AddManagedComputeDeployment("x", "org/model", "1", "org--model--nvidia"));

        var ok = foundry.AddManagedComputeDeployment("yy", "org/model", "1", "org--model--nvidia", acceleratorType: "A100_80GB");
        Assert.Equal("A100_80GB", ok.Resource.ResolveDeploymentTemplate().AcceleratorType);
    }

    [Fact]
    public void ReferencingComputeGetsAccountDefaultRolesOnParent()
    {
        var builder = TestApp.CreatePublishBuilder();
        var foundry = builder.AddFoundry("foundry");
        var chat = foundry.AddManagedComputeDeployment("chat", Gemma);

        // Consumers reference the deployment, so the account is only a transitive dependency. The annotation tells
        // Aspire's AzureResourcePreparer to grant any referencing compute resource the account's default roles.
#pragma warning disable ASPIREAZURE003
        var annotation = Assert.Single(chat.Resource.Annotations.OfType<ReferenceRoleAssignmentAnnotation>());
#pragma warning restore ASPIREAZURE003
        Assert.Same(foundry.Resource, annotation.Target);
        var defaults = Assert.Single(foundry.Resource.Annotations.OfType<DefaultRoleAssignmentsAnnotation>());
        Assert.Equal(defaults.Roles.OrderBy(r => r.Id), annotation.Roles.OrderBy(r => r.Id));
    }

    [Fact]
    public void AccountStateIsNotPropagatedToTheDeployment()
    {
        var builder = TestApp.CreatePublishBuilder();
        var foundry = builder.AddFoundry("foundry");
        var chat = foundry.AddManagedComputeDeployment("chat", Gemma);
        var embeddings = foundry.AddDeployment("embeddings", "text-embedding-3-small", "1", "OpenAI");

        // Regression (found in the Phase B e2e run): Aspire's run-mode provisioner publishes the account's state to
        // every IResourceWithParent descendant (the same lookup is built here). As a descendant, the deployment was
        // marked Running when the account finished, so WaitFor(chat) released ~20 minutes before the GPUs were ready.
        var children = builder.Resources.OfType<IResourceWithParent>().ToLookup(r => r.Parent)[foundry.Resource];
        Assert.Contains(embeddings.Resource, children);
        Assert.DoesNotContain(children, r => ReferenceEquals(r, chat.Resource));

        // The dashboard still nests the deployment under the account.
        var relationship = Assert.Single(chat.Resource.Annotations.OfType<ResourceRelationshipAnnotation>(), r => r.Type == "Parent");
        Assert.Same(foundry.Resource, relationship.Resource);
        Assert.Same(foundry.Resource, chat.Resource.Parent);
    }
}