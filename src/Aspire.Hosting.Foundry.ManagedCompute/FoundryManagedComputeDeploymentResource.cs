using System.Diagnostics.CodeAnalysis;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Azure.Provisioning;

namespace Aspire.Hosting.Foundry;

/// <summary>
/// A Microsoft Foundry managed compute deployment: an open model (e.g. from Hugging Face) served on dedicated GPUs
/// inside a Foundry account, exposed through the account's OpenAI-compatible <c>/openai/v1</c> endpoint.
/// </summary>
/// <remarks>
/// Unlike <see cref="FoundryDeploymentResource"/> (a serverless, pay-per-token deployment emitted inside the account's
/// Bicep module), a managed compute deployment bills per GPU-hour while it exists and is emitted as its own module
/// that references the parent account.
/// </remarks>
[Experimental(FoundryManagedComputeDiagnostics.ExperimentalId)]
public class FoundryManagedComputeDeploymentResource
    : AzureProvisionableAspireResource<CognitiveServicesManagedComputeDeployment>,
      IResourceWithConnectionString
{
    /// <summary>The SKU name used for managed compute deployments.</summary>
    public const string SkuName = "GlobalManagedCompute";

    /// <summary>The model format reported in connection properties.</summary>
    public const string ModelFormat = "HuggingFace";

    /// <summary>Creates a new managed compute deployment resource.</summary>
    /// <param name="name">The Aspire resource name (also the default deployment name).</param>
    /// <param name="model">The model to deploy.</param>
    /// <param name="parent">The parent Foundry account.</param>
    /// <param name="configureInfrastructure">Configures the Azure.Provisioning infrastructure.</param>
    public FoundryManagedComputeDeploymentResource(
        string name,
        FoundryManagedComputeModel model,
        FoundryResource parent,
        Action<AzureResourceInfrastructure> configureInfrastructure)
        : base(name, configureInfrastructure)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(model);
        Parent = parent;
        Model = model;
        DeploymentName = name;
    }

    /// <summary>The parent Foundry account.</summary>
    /// <remarks>
    /// Deliberately not exposed through <see cref="IResourceWithParent"/>: in run mode the Azure provisioner copies a
    /// parent's state (including <c>Running</c>) to every <see cref="IResourceWithParent"/> descendant, which would
    /// release <c>WaitFor(deployment)</c> as soon as the account finishes, minutes before this separately deployed
    /// module (and its GPUs) is ready. Dashboard nesting uses a parent relationship annotation instead.
    /// </remarks>
    public FoundryResource Parent { get; }

    /// <inheritdoc />
    public override string ResourceTypeDisplayName => "Microsoft Foundry Managed Compute Deployment";

    /// <summary>The model to deploy.</summary>
    public FoundryManagedComputeModel Model { get; set; }

    /// <summary>
    /// The deployment name in Azure; this is the <c>model</c> value clients send to <c>/openai/v1</c>.
    /// Defaults to the Aspire resource name.
    /// </summary>
    public string DeploymentName { get; set; }

    /// <summary>
    /// The deployment template name or suffix (e.g. <c>256k-nvidia-a100</c>). When <see langword="null"/>, the
    /// model's default template is used.
    /// </summary>
    public string? DeploymentTemplate { get; set; }

    /// <summary>
    /// Overrides the accelerator type inferred from the template (e.g. <c>A100_80GB</c>).
    /// </summary>
    public string? AcceleratorType { get; set; }

    /// <summary>The number of model instances (the SKU capacity). Each instance bills its template's GPUs.</summary>
    public int Instances { get; set; } = 1;

    /// <summary>The ARM <c>versionUpgradeOption</c>.</summary>
    public string VersionUpgradeOption { get; set; } = "OnceNewDefaultVersionAvailable";

    /// <summary>Resolves the deployment template that will be deployed.</summary>
    public FoundryManagedComputeDeploymentTemplate ResolveDeploymentTemplate() => Model.ResolveDeploymentTemplate(DeploymentTemplate);

    /// <summary>
    /// The connection string: the parent account's connection string plus <c>Deployment={DeploymentName}</c>,
    /// matching <see cref="FoundryDeploymentResource"/> so existing Aspire client integrations work unchanged.
    /// </summary>
    public ReferenceExpression ConnectionStringExpression =>
        ReferenceExpression.Create($"{Parent};Deployment={DeploymentName}");

    /// <summary>
    /// The OpenAI-compatible base URI (<c>https://{account}.services.ai.azure.com/openai/v1</c>).
    /// </summary>
    public ReferenceExpression OpenAIBaseUri =>
        ReferenceExpression.Create($"{Parent.AIFoundryApiEndpoint}openai/v1");

    IEnumerable<KeyValuePair<string, ReferenceExpression>> IResourceWithConnectionString.GetConnectionProperties()
        => ((IResourceWithConnectionString)Parent).CombineProperties(
        [
            new("ModelName", ReferenceExpression.Create($"{DeploymentName}")),
            new("Format", ReferenceExpression.Create($"{ModelFormat}")),
            new("Version", ReferenceExpression.Create($"{Model.Version}")),
            new("Deployment", ReferenceExpression.Create($"{DeploymentName}")),
            new("OpenAIBaseUri", OpenAIBaseUri),
        ]);

    /// <inheritdoc />
    public override CognitiveServicesManagedComputeDeployment FromExisting(string bicepIdentifier)
        => CognitiveServicesManagedComputeDeployment.FromExisting(bicepIdentifier);

    /// <inheritdoc />
    public override void SetName(CognitiveServicesManagedComputeDeployment provisionableResource, BicepValue<string> name)
        => provisionableResource.Name = name;
}
