using Azure.Core;
using Azure.Provisioning;
using Azure.Provisioning.CognitiveServices;
using Azure.Provisioning.Primitives;

/// <summary>Minimal Azure.Provisioning model for <c>Microsoft.CognitiveServices/accounts/managedComputeDeployments</c>.</summary>
internal sealed class ManagedComputeDeployment(string bicepIdentifier)
    : ProvisionableResource(bicepIdentifier, "Microsoft.CognitiveServices/accounts/managedComputeDeployments", "2026-11-01")
{
    private BicepValue<string>? _name, _model, _template, _accelerator;
    private CognitiveServicesSku? _sku;
    private ResourceReference<CognitiveServicesAccount>? _parent;

    public BicepValue<string> Name { get { Initialize(); return _name!; } set { Initialize(); _name!.Assign(value); } }
    public CognitiveServicesSku Sku { get { Initialize(); return _sku!; } set { Initialize(); AssignOrReplace(ref _sku, value); } }
    public BicepValue<string> Model { get { Initialize(); return _model!; } set { Initialize(); _model!.Assign(value); } }
    public BicepValue<string> DeploymentTemplate { get { Initialize(); return _template!; } set { Initialize(); _template!.Assign(value); } }
    public BicepValue<string> AcceleratorType { get { Initialize(); return _accelerator!; } set { Initialize(); _accelerator!.Assign(value); } }
    public CognitiveServicesAccount? Parent { get { Initialize(); return _parent!.Value; } set { Initialize(); _parent!.Value = value; } }

    protected override void DefineProvisionableProperties()
    {
        base.DefineProvisionableProperties();
        _name = DefineProperty<string>(nameof(Name), ["name"], isRequired: true);
        _sku = DefineModelProperty<CognitiveServicesSku>(nameof(Sku), ["sku"]);
        _model = DefineProperty<string>(nameof(Model), ["properties", "model"]);
        _template = DefineProperty<string>(nameof(DeploymentTemplate), ["properties", "deploymentTemplate"]);
        _accelerator = DefineProperty<string>(nameof(AcceleratorType), ["properties", "acceleratorType"]);
        _parent = DefineResource<CognitiveServicesAccount>(nameof(Parent), ["parent"], isRequired: true);
    }
}
