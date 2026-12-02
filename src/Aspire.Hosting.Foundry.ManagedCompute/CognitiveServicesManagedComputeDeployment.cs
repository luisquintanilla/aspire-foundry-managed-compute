using Azure.Core;
using Azure.Provisioning;
using Azure.Provisioning.CognitiveServices;
using Azure.Provisioning.Primitives;

namespace Aspire.Hosting.Foundry;

/// <summary>
/// Azure.Provisioning model for <c>Microsoft.CognitiveServices/accounts/managedComputeDeployments</c>.
/// </summary>
/// <remarks>
/// <c>Azure.Provisioning.CognitiveServices</c> has no typed class for this resource yet (see <c>docs/gaps.md</c>),
/// so this follows the shape of the generated classes in that package.
/// </remarks>
public class CognitiveServicesManagedComputeDeployment : ProvisionableResource
{
    /// <summary>The ARM resource type.</summary>
    public static readonly ResourceType ManagedComputeDeploymentResourceType = "Microsoft.CognitiveServices/accounts/managedComputeDeployments";

    /// <summary>The default ARM API version.</summary>
    public const string DefaultResourceVersion = "2026-11-01";

    private BicepValue<string>? _name;
    private CognitiveServicesSku? _sku;
    private ManagedComputeDeploymentProperties? _properties;
    private BicepValue<ResourceIdentifier>? _id;
    private ResourceReference<CognitiveServicesAccount>? _parent;

    /// <summary>Creates a new managed compute deployment.</summary>
    /// <param name="bicepIdentifier">The Bicep identifier.</param>
    /// <param name="resourceVersion">The API version; defaults to <see cref="DefaultResourceVersion"/>.</param>
    public CognitiveServicesManagedComputeDeployment(string bicepIdentifier, string? resourceVersion = default)
        : base(bicepIdentifier, ManagedComputeDeploymentResourceType, resourceVersion ?? DefaultResourceVersion)
    {
    }

    /// <summary>The deployment name.</summary>
    public BicepValue<string> Name
    {
        get { Initialize(); return _name!; }
        set { Initialize(); _name!.Assign(value); }
    }

    /// <summary>The SKU. <c>name</c> is <c>GlobalManagedCompute</c>; <c>capacity</c> is the instance count.</summary>
    public CognitiveServicesSku Sku
    {
        get { Initialize(); return _sku!; }
        set { Initialize(); AssignOrReplace(ref _sku, value); }
    }

    /// <summary>The deployment properties.</summary>
    public ManagedComputeDeploymentProperties Properties
    {
        get { Initialize(); return _properties!; }
        set { Initialize(); AssignOrReplace(ref _properties, value); }
    }

    /// <summary>The resource ID.</summary>
    public BicepValue<ResourceIdentifier> Id
    {
        get { Initialize(); return _id!; }
    }

    /// <summary>The parent Foundry (Cognitive Services) account.</summary>
    public CognitiveServicesAccount? Parent
    {
        get { Initialize(); return _parent!.Value; }
        set { Initialize(); _parent!.Value = value; }
    }

    /// <inheritdoc />
    protected override void DefineProvisionableProperties()
    {
        base.DefineProvisionableProperties();
        _name = DefineProperty<string>("Name", ["name"], isRequired: true);
        _sku = DefineModelProperty<CognitiveServicesSku>("Sku", ["sku"]);
        _properties = DefineModelProperty<ManagedComputeDeploymentProperties>("Properties", ["properties"]);
        _id = DefineProperty<ResourceIdentifier>("Id", ["id"], isOutput: true);
        _parent = DefineResource<CognitiveServicesAccount>("Parent", ["parent"], isRequired: true);
    }

    /// <summary>Creates a reference to an existing managed compute deployment.</summary>
    /// <param name="bicepIdentifier">The Bicep identifier.</param>
    /// <param name="resourceVersion">The API version.</param>
    public static CognitiveServicesManagedComputeDeployment FromExisting(string bicepIdentifier, string? resourceVersion = default)
        => new(bicepIdentifier, resourceVersion) { IsExistingResource = true };
}

/// <summary>
/// The <c>properties</c> of a <c>managedComputeDeployments</c> resource.
/// </summary>
public class ManagedComputeDeploymentProperties : ProvisionableConstruct
{
    private BicepValue<string>? _model;
    private BicepValue<string>? _deploymentTemplate;
    private BicepValue<string>? _acceleratorType;
    private BicepValue<string>? _versionUpgradeOption;
    private BicepValue<string>? _provisioningState;

    /// <summary>The registry model asset ID, e.g. <c>azureml://registries/azure-huggingface/models/{name}/versions/{version}</c>.</summary>
    public BicepValue<string> Model
    {
        get { Initialize(); return _model!; }
        set { Initialize(); _model!.Assign(value); }
    }

    /// <summary>The deployment template asset ID, e.g. <c>azureml://registries/azure-huggingface/deploymenttemplates/{template}/labels/latest</c>.</summary>
    public BicepValue<string> DeploymentTemplate
    {
        get { Initialize(); return _deploymentTemplate!; }
        set { Initialize(); _deploymentTemplate!.Assign(value); }
    }

    /// <summary>The accelerator type, e.g. <c>A100_80GB</c>. Must match the template.</summary>
    public BicepValue<string> AcceleratorType
    {
        get { Initialize(); return _acceleratorType!; }
        set { Initialize(); _acceleratorType!.Assign(value); }
    }

    /// <summary>The version upgrade option, e.g. <c>OnceNewDefaultVersionAvailable</c>.</summary>
    public BicepValue<string> VersionUpgradeOption
    {
        get { Initialize(); return _versionUpgradeOption!; }
        set { Initialize(); _versionUpgradeOption!.Assign(value); }
    }

    /// <summary>The provisioning state (output only).</summary>
    public BicepValue<string> ProvisioningState
    {
        get { Initialize(); return _provisioningState!; }
    }

    /// <inheritdoc />
    protected override void DefineProvisionableProperties()
    {
        base.DefineProvisionableProperties();
        _model = DefineProperty<string>("Model", ["model"]);
        _deploymentTemplate = DefineProperty<string>("DeploymentTemplate", ["deploymentTemplate"]);
        _acceleratorType = DefineProperty<string>("AcceleratorType", ["acceleratorType"]);
        _versionUpgradeOption = DefineProperty<string>("VersionUpgradeOption", ["versionUpgradeOption"]);
        _provisioningState = DefineProperty<string>("ProvisioningState", ["provisioningState"], isOutput: true);
    }
}
