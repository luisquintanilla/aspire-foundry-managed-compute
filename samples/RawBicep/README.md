# RawBicep: managed compute with stock Aspire (the "before")

This AppHost references only `Aspire.Hosting.Foundry`, not the prototype library. It shows what it takes today to add a Foundry **managed compute** deployment (`Microsoft.CognitiveServices/accounts/managedComputeDeployments`):

1. **Declare the resource yourself.** `Azure.Provisioning.CognitiveServices` has no typed class for it, so this sample adds a ~30-line `ProvisionableResource` subclass (`ManagedComputeDeployment.cs`).
2. **Patch the Foundry account's Bicep** with `ConfigureInfrastructure`, using model, template and accelerator IDs copied by hand.
3. **Wire consumers manually.** There is no Aspire resource for the deployment, so you get no connection string, `WaitFor`, health or state, or role assignment. Consumers reference the account and receive the deployment name separately.

The emitted module adds this to the account (it compiles with `az bicep build`; BCP081 is expected because the type has no published Bicep types):

```bicep
resource chat 'Microsoft.CognitiveServices/accounts/managedComputeDeployments@2026-11-01' = {
  name: 'chat'
  sku: { name: 'GlobalManagedCompute', capacity: 1 }
  properties: {
    model: 'azureml://registries/azure-huggingface/models/google--gemma-4-26b-a4b-it/versions/7'
    deploymentTemplate: 'azureml://registries/azure-huggingface/deploymenttemplates/google--gemma-4-26b-a4b-it--256k-nvidia-a100/labels/latest'
    acceleratorType: 'A100_80GB'
  }
  parent: foundry
}
```

Compare with [`../AIChatWeb`](../AIChatWeb), where `foundry.AddManagedComputeDeployment("chat", model)` does all of this. That version also gives you a typed catalog, template validation, a referenceable connection string and roles.

## Inspect the Bicep without deploying

```bash
ManagedCompute__AllowGpuDeployment=true dotnet run -- --operation publish --publisher manifest --output-path ./out
```

On PowerShell, set `$env:ManagedCompute__AllowGpuDeployment='true'` first. This only writes files to `./out`; nothing is provisioned. `out/` is git-ignored.

## Running it

Running it provisions real Azure resources. The GPU deployment is billed per hour while it exists and is only added when `ManagedCompute:AllowGpuDeployment` is `true`. Configure Azure through user secrets (`Azure:SubscriptionId`, `Azure:Location`, and optionally `Azure:ResourceGroup`), never committed files. For teardown, see [`../AIChatWeb/README.md`](../AIChatWeb/README.md#teardown).
