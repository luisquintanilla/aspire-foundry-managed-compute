# Aspire provisioning bug repros

Minimal single-file Aspire AppHosts ([C# file-based apps](https://learn.microsoft.com/dotnet/core/sdk/file-based-apps))
for two Azure provisioning bugs found while building this prototype. Each `apphost.cs`
is self-contained: no project file and no clone of this repo needed.

None of them deploys anything billable: no GPUs and no model deployments.

| Folder | Bug | Upstream issue |
| --- | --- | --- |
| [`foundry-project-waitfor`](foundry-project-waitfor/apphost.cs) | Stock Foundry: `project` shows Running, and `WaitFor(project)` releases, before the project's own ARM deployment finishes. | [microsoft/aspire#ISSUE1](https://github.com/microsoft/aspire/issues/ISSUE1) |
| [`child-running-before-provisioned`](child-running-before-provisioned/apphost.cs) | Same bug with a 30-line custom `IResourceWithParent` Bicep child. It's deterministic and quicker than Foundry (no capability host). | [microsoft/aspire#ISSUE1](https://github.com/microsoft/aspire/issues/ISSUE1) |
| [`drift-probe-unlisted-type`](drift-probe-unlisted-type/apphost.cs) | The second `aspire run` fails with `InvalidOperationException: Invalid resource type ...` when a cached `id` output's type isn't in the provider's registered types. | [microsoft/aspire#ISSUE2](https://github.com/microsoft/aspire/issues/ISSUE2) |

## Running

Prerequisites: .NET 10+ SDK, the [Aspire CLI](https://aspire.dev), and the Azure CLI (`az login`).

Point Aspire at a subscription and a throwaway resource group. Environment variables
keep the values out of any file:

```powershell
$env:Azure__SubscriptionId = "<subscription-id>"
$env:Azure__Location = "eastus2"
$env:Azure__ResourceGroup = "<throwaway-rg>"
$env:Azure__AllowResourceGroupCreation = "true"
$env:Azure__CredentialSource = "AzureCli"

cd repros/<folder>
aspire run          # or: dotnet run apphost.cs
```

Watch the states in the dashboard, or poll from another terminal in the same folder:

```powershell
aspire describe --format json
```

- **`foundry-project-waitfor` and `child-running-before-provisioned`**: compare when
  `waiter` starts with when the child's deployment completes. Use the child's console log
  (`aspire logs project` / `aspire logs child`) or the resource group's deployment history.
- **`drift-probe-unlisted-type`**: run it, stop it with Ctrl+C, then run it again. The
  second run fails.

## Cleanup

```powershell
az group delete -n <throwaway-rg> --yes
```

Aspire caches deployment state per AppHost under `~/.aspire/secrets/apphost-<hash>/`.
Delete that folder too, or the next run will try to reuse outputs from the deleted
resource group.

## Observed (Aspire 17.0.0, eastus2)

Timestamps are local; the ARM times come from `az deployment group list`.

**`foundry-project-waitfor`**

```text
20:46:51.9  project: Waiting for Deployment     (project ARM deployment running)
20:46:54.0  foundry: Running  project: Running  waiter: Running
20:46:55.0  project: Provisioned 1 Azure resources   waiter: Finished
20:46:59.1  project: Provisioned 3 Azure resources
20:46:59.2  ARM: deployment 'project' Succeeded (duration 9.5 s)
20:47:01.2  project: Running
```

**`child-running-before-provisioned`**

```text
20:47:47.5  ARM: deployment 'parent' Succeeded
20:47:49.0  parent: Running  waiter: Running  child: Compiling ARM template
20:47:50.0  waiter: Finished
20:47:54.1  child: Waiting for Deployment
20:48:08.1  ARM: deployment 'child' Succeeded (duration 15.1 s)
20:48:13.0  child: Running
```

**`drift-probe-unlisted-type`** (second run)

```text
probe: Failed to Provision
System.InvalidOperationException: Invalid resource type Microsoft.CognitiveServices/accounts/deployments
   at Azure.ResourceManager.Resources.ResourceProviderCollection.GetApiVersionAsync(...)
   at Azure.ResourceManager.Resources.GenericResource.GetApiVersionAsync(...)
   at Azure.ResourceManager.Resources.GenericResource.GetAsync(...)
   at Aspire.Hosting.Azure.Provisioning.Internal.DefaultArmClientProvider.DefaultArmClient.ResourceExistsAsync(...)
   at Aspire.Hosting.Azure.AzureProvisioningController.IsMissingCachedResourceAsync(...)
   at Aspire.Hosting.Azure.AzureProvisioningController.ProcessResourceAsync(...)
```
