using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Aspire.Hosting.Foundry;
using Azure.Provisioning;
using Azure.Provisioning.CognitiveServices;

namespace Aspire.Hosting;

/// <summary>
/// Extension methods for adding Microsoft Foundry managed compute deployments to an Aspire application model.
/// </summary>
[Experimental(FoundryManagedComputeDiagnostics.ExperimentalId)]
public static partial class FoundryManagedComputeExtensions
{
    /// <summary>
    /// Adds a managed compute deployment of a catalog model (e.g. a Hugging Face model) to a Foundry account.
    /// </summary>
    /// <param name="builder">The Foundry account.</param>
    /// <param name="name">The resource name; also the default deployment name that clients pass as <c>model</c>.</param>
    /// <param name="model">The model, e.g. <c>FoundryManagedComputeModel.HuggingFace.Google.Gemma4_26B_A4B_It</c>.</param>
    /// <returns>The deployment resource builder.</returns>
    /// <remarks>
    /// Managed compute deployments run on dedicated GPUs and bill per hour for as long as they exist, even when idle.
    /// Delete the deployment (or the resource group) when you are done.
    /// </remarks>
    public static IResourceBuilder<FoundryManagedComputeDeploymentResource> AddManagedComputeDeployment(
        this IResourceBuilder<FoundryResource> builder,
        [ResourceName] string name,
        FoundryManagedComputeModel model)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(model);

        if (builder.Resource.IsEmulator)
        {
            throw new InvalidOperationException(
                "Managed compute deployments are not supported when the parent Foundry resource is configured with RunAsFoundryLocal().");
        }

        ValidateDeploymentName(name);

        var resource = new FoundryManagedComputeDeploymentResource(name, model, builder.Resource, ConfigureInfrastructure);
        if (model.DefaultDeploymentTemplate is not null)
        {
            // Fail fast on a bad catalog entry rather than at provisioning time.
            resource.ResolveDeploymentTemplate();
        }

        // Consumers reference the deployment, not the account, so the account is only a transitive
        // dependency. Grant referencing compute resources the account's default data-plane roles (the same roles a
        // direct account reference gets), mirroring how Foundry hosted agents handle this.
        var roles = builder.Resource.TryGetLastAnnotation<DefaultRoleAssignmentsAnnotation>(out var defaults)
            ? new HashSet<RoleDefinition>(defaults.Roles)
            : [new RoleDefinition(CognitiveServicesBuiltInRole.CognitiveServicesOpenAIUser.ToString(), CognitiveServicesBuiltInRole.GetBuiltInRoleName(CognitiveServicesBuiltInRole.CognitiveServicesOpenAIUser))];
#pragma warning disable ASPIREAZURE003
        resource.Annotations.Add(new ReferenceRoleAssignmentAnnotation(builder.Resource, roles));
#pragma warning restore ASPIREAZURE003

        return builder.ApplicationBuilder.AddResource(resource)
            .WithParentRelationship(builder);
    }

    /// <summary>
    /// Adds a managed compute deployment of a model that is not in the generated catalog.
    /// </summary>
    /// <param name="builder">The Foundry account.</param>
    /// <param name="name">The resource name; also the default deployment name.</param>
    /// <param name="huggingFaceId">The Hugging Face Hub ID, e.g. <c>google/gemma-4-26B-A4B-it</c>.</param>
    /// <param name="version">The registry model version.</param>
    /// <param name="deploymentTemplate">The full deployment template name, e.g. <c>google--gemma-4-26b-a4b-it--256k-nvidia-a100</c>.</param>
    /// <param name="acceleratorType">The accelerator type; inferred from <paramref name="deploymentTemplate"/> when omitted.</param>
    /// <returns>The deployment resource builder.</returns>
    public static IResourceBuilder<FoundryManagedComputeDeploymentResource> AddManagedComputeDeployment(
        this IResourceBuilder<FoundryResource> builder,
        [ResourceName] string name,
        string huggingFaceId,
        string version,
        string deploymentTemplate,
        string? acceleratorType = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(huggingFaceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        ArgumentException.ThrowIfNullOrWhiteSpace(deploymentTemplate);

        var template = FoundryManagedComputeDeploymentTemplate.FromName(deploymentTemplate);
        if (template is null)
        {
            if (string.IsNullOrWhiteSpace(acceleratorType))
            {
                throw new ArgumentException(
                    $"The accelerator type can't be inferred from deployment template '{deploymentTemplate}'; pass acceleratorType (e.g. 'A100_80GB').",
                    nameof(acceleratorType));
            }

            template = new FoundryManagedComputeDeploymentTemplate(deploymentTemplate, acceleratorType);
        }
        else if (!string.IsNullOrWhiteSpace(acceleratorType))
        {
            template = template with { AcceleratorType = acceleratorType };
        }

        var model = new FoundryManagedComputeModel
        {
            Name = FoundryManagedComputeModel.GetRegistryModelName(huggingFaceId),
            Version = version,
            HuggingFaceId = huggingFaceId,
            DeploymentTemplates = [template],
            DefaultDeploymentTemplate = template.Name,
        };

        return builder.AddManagedComputeDeployment(name, model);
    }

    /// <summary>
    /// Selects the deployment template by exact name or suffix, e.g. <c>256k-nvidia-a100</c> or <c>128k-nvidia-2xa100</c>.
    /// </summary>
    /// <param name="builder">The deployment.</param>
    /// <param name="deploymentTemplate">The template name or suffix.</param>
    /// <returns>The deployment resource builder.</returns>
    public static IResourceBuilder<FoundryManagedComputeDeploymentResource> WithDeploymentTemplate(
        this IResourceBuilder<FoundryManagedComputeDeploymentResource> builder,
        string deploymentTemplate)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(deploymentTemplate);

        builder.Resource.Model.ResolveDeploymentTemplate(deploymentTemplate);
        builder.Resource.DeploymentTemplate = deploymentTemplate;
        return builder;
    }

    /// <summary>
    /// Sets the number of model instances. Each instance bills the GPUs of its deployment template.
    /// </summary>
    /// <param name="builder">The deployment.</param>
    /// <param name="instances">The instance count (at least 1).</param>
    /// <returns>The deployment resource builder.</returns>
    public static IResourceBuilder<FoundryManagedComputeDeploymentResource> WithInstances(
        this IResourceBuilder<FoundryManagedComputeDeploymentResource> builder,
        int instances)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentOutOfRangeException.ThrowIfLessThan(instances, 1);

        builder.Resource.Instances = instances;
        return builder;
    }

    /// <summary>
    /// Sets the deployment name in Azure (the <c>model</c> value clients send). Defaults to the resource name.
    /// </summary>
    /// <param name="builder">The deployment.</param>
    /// <param name="deploymentName">2-64 characters: letters, digits, <c>_</c> and <c>-</c>.</param>
    /// <returns>The deployment resource builder.</returns>
    public static IResourceBuilder<FoundryManagedComputeDeploymentResource> WithDeploymentName(
        this IResourceBuilder<FoundryManagedComputeDeploymentResource> builder,
        string deploymentName)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ValidateDeploymentName(deploymentName);

        builder.Resource.DeploymentName = deploymentName;
        return builder;
    }

    /// <summary>
    /// Configures properties of the deployment resource.
    /// </summary>
    /// <param name="builder">The deployment.</param>
    /// <param name="configure">The callback.</param>
    /// <returns>The deployment resource builder.</returns>
    public static IResourceBuilder<FoundryManagedComputeDeploymentResource> WithProperties(
        this IResourceBuilder<FoundryManagedComputeDeploymentResource> builder,
        Action<FoundryManagedComputeDeploymentResource> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);

        configure(builder.Resource);
        ValidateDeploymentName(builder.Resource.DeploymentName);
        ArgumentOutOfRangeException.ThrowIfLessThan(builder.Resource.Instances, 1, $"{nameof(FoundryManagedComputeDeploymentResource)}.{nameof(FoundryManagedComputeDeploymentResource.Instances)}");
        return builder;
    }

    private static void ValidateDeploymentName(string deploymentName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deploymentName);
        if (!DeploymentNameRegex().IsMatch(deploymentName))
        {
            throw new ArgumentException(
                $"Deployment name '{deploymentName}' is invalid. Use 2-64 characters: letters, digits, '_' and '-'.",
                nameof(deploymentName));
        }
    }

    [GeneratedRegex("^[A-Za-z0-9_-]{2,64}$")]
    private static partial Regex DeploymentNameRegex();

    private static void ConfigureInfrastructure(AzureResourceInfrastructure infra)
    {
        var resource = (FoundryManagedComputeDeploymentResource)infra.AspireResource;
        var template = resource.ResolveDeploymentTemplate();

        var account = resource.Parent.AddAsExistingResource(infra);

        var deployment = AzureProvisioningResource.CreateExistingOrNewProvisionableResource(
            infra,
            (identifier, name) =>
            {
                var existing = resource.FromExisting(identifier);
                existing.Parent = account;
                existing.Name = name;
                return existing;
            },
            infra => new CognitiveServicesManagedComputeDeployment(infra.AspireResource.GetBicepIdentifier())
            {
                Parent = account,
                Name = resource.DeploymentName,
                Sku = new CognitiveServicesSku
                {
                    Name = FoundryManagedComputeDeploymentResource.SkuName,
                    Capacity = resource.Instances,
                },
                Properties = new ManagedComputeDeploymentProperties
                {
                    Model = resource.Model.ModelUri,
                    DeploymentTemplate = template.Uri,
                    AcceleratorType = resource.AcceleratorType ?? template.AcceleratorType,
                    VersionUpgradeOption = resource.VersionUpgradeOption,
                },
            });

        // Not named "id": in run mode Aspire probes a cached "id" output with GenericResource.GetAsync, which can't resolve
        // an api-version for this unlisted child type and fails provisioning on every run after the first.
        infra.Add(new ProvisioningOutput("resourceId", typeof(string)) { Value = deployment.Id });
        infra.Add(new ProvisioningOutput("name", typeof(string)) { Value = deployment.Name });
    }
}
