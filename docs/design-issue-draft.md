# Draft: design issue for microsoft/aspire

> **Status: draft, not filed.** This is the proposed text of a design issue for [microsoft/aspire](https://github.com/microsoft/aspire). It is filed only with an explicit go-ahead.

---

## Title

Foundry: support managed compute deployments (open-weight Hugging Face models on dedicated GPUs)

## Summary

`Aspire.Hosting.Foundry` models serverless (pay-per-token) deployments through `FoundryResource.AddDeployment`. Microsoft Foundry also runs open-weight models from the Hugging Face Hub on **managed compute**: dedicated GPU deployments billed per hour, on the same AIServices account and the same OpenAI-compatible `/openai/v1` endpoint. The [`hf azure`](https://github.com/huggingface/hf-azure) CLI extension deploys these today, but outside of Aspire.

This proposal adds a typed child resource so an AppHost can do this:

```csharp
var foundry = builder.AddFoundry("foundry");

var chat = foundry.AddManagedComputeDeployment("chat", FoundryManagedComputeModel.HuggingFace.Google.Gemma4_26B_A4B_It);
var embeddings = foundry.AddDeployment("embeddings", FoundryModel.OpenAI.TextEmbedding3Small);

builder.AddProject<Projects.Web>("web")
    .WithReference(chat).WaitFor(chat)
    .WithReference(embeddings).WaitFor(embeddings);
```

The web project consumes `chat` with the existing `Aspire.Azure.AI.Extensions.OpenAI` client integration, unchanged.

A working prototype, with tests, samples, and live measurements, is at <https://github.com/luisquintanilla/aspire-foundry-managed-compute>.

## Proposed API (experimental)

| Member | Purpose |
| --- | --- |
| `IResourceBuilder<FoundryResource>.AddManagedComputeDeployment(name, FoundryManagedComputeModel model)` | Adds a deployment from a typed catalog entry. |
| `AddManagedComputeDeployment(name, hfId, version, deploymentTemplate, acceleratorType?)` | Escape hatch for models that aren't in the catalog. |
| `WithDeploymentTemplate(string)`, `WithInstances(int)`, `WithDeploymentName(string)`, `WithProperties(Action<…>)` | Tune the serving recipe and capacity. |
| `FoundryManagedComputeModel.HuggingFace.{Publisher}.{Model}` | Catalog generated from the public `azure-huggingface` registry, alongside the existing `FoundryModel` generator. |

The resource emits its own Bicep module for `Microsoft.CognitiveServices/accounts/managedComputeDeployments` (api `2026-11-01`, sku `GlobalManagedCompute`) with `parent: foundry`. Its connection string matches `FoundryDeploymentResource` (account connection string plus `;Deployment={name}`), and referencing compute receives the account's data-plane roles.

## Why a child resource, not a custom resource that shells out to `hf azure`

A CLI-backed custom resource bypasses Aspire's provisioning. You lose Bicep and `aspire publish`, role assignments, `RunAsExisting`/`PublishAsExisting`, deployment state caching, and `WaitFor`, and every machine needs Python. The ARM resource is small and stable, so modeling it directly composes with everything Foundry already supports.

## Findings from a live run (eastus2, 1×A100 80GB)

- **Provisioning time:** ~19–21 minutes to `Succeeded`, and ~4–7.5 minutes to delete. A re-PUT of an unchanged body returns in ~2 seconds, so Aspire's cached re-runs are cheap.
- **Inference:** both `{account}.services.ai.azure.com/openai/v1` and `{account}.cognitiveservices.azure.com/openai/v1` route by deployment name. Chat Completions, Responses, streaming, and tool calling work, and Entra ID is the only auth.
- **Roles:** Cognitive Services User plus Cognitive Services OpenAI User suffice; no additional Foundry role is needed.
- **`acceleratorType`** is optional. ARM derives it from the deployment template.
- **Scale-to-zero** isn't on-demand. Capacity 0 is accepted but inference then returns 404, and scaling back to 1 took ~35 minutes.
- **Model bake-off:** gemma-4-26B-A4B-it, Qwen3.8-27B, gpt-oss-20b, and granite-4.2-30b all deployed on one A100. Gemma was the most reliable for tool-calling chat. Details are in the prototype's `docs/spikes.md`.

## Bug found: account state propagates to separately provisioned children

`AzureProvisioningController.PublishUpdateToResourceTreeAsync` publishes an Azure resource's state to every `IResourceWithParent` descendant. When the account finishes provisioning, each child is marked `Running`.

That is right for children provisioned inside the parent's module (standard deployments). It is wrong for children that have their own module, which are provisioned later. In the prototype, the managed compute deployment initially derived from `AzureProvisionableAspireResourceWithParent<,>`, so `WaitFor(chat)` released the web app about 20 minutes before the GPU deployment existed.

Foundry's `ProjectResource` and `ConnectionResource` use the same base class with their own modules, so they are probably affected too.

**Suggested fix:** in that propagation, skip descendants that are themselves `IAzureResource`s with their own provisioning, and let their own provisioning report their state. The prototype works around this with `WithParentRelationship` and a plain `Parent` property instead of `IResourceWithParent`.

## Bug found: drift probe throws for child resource types

On restart, `AzureProvisioningController` checks whether a cached deployment still exists (`IsMissingCachedResourceAsync`). It reads the cached `id` output and calls `ArmClient`'s generic `GetAsync`. That resolves the api-version from the provider's registered resource types. `accounts/managedComputeDeployments` isn't listed, so the call throws `InvalidOperationException: Invalid resource type …`. Only `RequestFailedException` and `CredentialUnavailableException` are caught, so the resource shows "Failed to Provision" on every restart.

**Suggested fix:** treat `InvalidOperationException` as "unknown" (keep the cache), or pass an explicit api-version for the resource. The prototype works around it by outputting `resourceId` instead of `id`, which gives up drift detection.

## Default capacity throttles the AI Chat template

`AddDeployment` defaults to `SkuCapacity = 1`, which is 1K tokens per minute for `text-embedding-3-small`. With that default, the `aichatweb --aspire` ingestion is throttled on first run. The prototype sets 50. Consider a larger default, or set it in the template.

## Other gaps

- `FoundryResource.AddDeployment` and the deployment configuration hooks are internal, so an external package can't share the deployment base type.
- `AzureResourcePreparer` is internal, so child resources can't plug into role inference. The prototype uses `ReferenceRoleAssignmentAnnotation` (`ASPIREAZURE003`).
- `Azure.Provisioning.CognitiveServices` has no typed `managedComputeDeployments`, and no Bicep types are published (BCP081). The prototype hand-writes the construct.
- The `aichatweb --aspire` template still emits the retired `Aspire.Azure.AI.OpenAI` package and the deprecated `Aspire.AppHost.Sdk`.

## Open questions

1. Should this live in `Aspire.Hosting.Foundry`, or in a separate package?
2. Should the managed compute catalog ship as `FoundryModel.HuggingFace.*` or as a separate type? Managed compute entries also carry a deployment template and an accelerator.
3. How should GPU cost be surfaced? The prototype's samples make GPU deployment opt-in through configuration.
4. Should `RunAsFoundryLocal()` map managed compute models to local equivalents, or keep throwing as the prototype does?
