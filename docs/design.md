# Design: Foundry managed compute in Aspire

## Goal

Make it natural to run open-weight Hugging Face models on [Microsoft Foundry managed compute](https://learn.microsoft.com/azure/ai-foundry/) from an Aspire AppHost, the way `AddDeployment` works for serverless (pay-per-token) models today. The [`hf azure`](https://github.com/huggingface/hf-azure) CLI extension was used as a **reference** for the ARM shape, the catalog and the deployment recipes. Aspire never invokes it.

## Why a child resource of `FoundryResource`, not a custom resource with a CLI

| Option | Verdict |
| --- | --- |
| Custom resource that shells out to `hf azure` | Rejected. It bypasses Aspire's provisioning, so you lose Bicep and `aspire publish`, role assignments, `RunAsExisting` and deployment state, and it needs Python on every machine. |
| Raw `ConfigureInfrastructure` on the account | Works today ([`samples/RawBicep`](../samples/RawBicep)), but it is untyped and has no connection string, `WaitFor` or roles. |
| **Typed child `AzureProvisioningResource` under `FoundryResource`** | **Chosen.** It mirrors `FoundryDeploymentResource`, so `WithReference`, client integrations, publish and roles all compose. |

Managed compute deployments are ARM resources: `Microsoft.CognitiveServices/accounts/managedComputeDeployments` (api `2026-11-01`, sku `GlobalManagedCompute`). They sit on the same AIServices account as standard deployments. Inference uses the account's OpenAI-compatible `/openai/v1` endpoint with the deployment name as `model`, and Entra ID only.

## API (all `[Experimental("ASPIREFOUNDRYMC001")]`)

```csharp
var foundry = builder.AddFoundry("foundry");

var chat = foundry.AddManagedComputeDeployment("chat", FoundryManagedComputeModel.HuggingFace.Google.Gemma4_26B_A4B_It)
    .WithDeploymentTemplate("256k-nvidia-h100")   // optional: exact name or suffix
    .WithInstances(1);                              // optional: sku capacity

// Models that aren't in the generated catalog:
foundry.AddManagedComputeDeployment("custom", "org/model", version: "3", deploymentTemplate: "org--model--32k-nvidia-a100");

builder.AddProject<Projects.Web>("web").WithReference(chat).WaitFor(chat);
```

| Member | Purpose |
| --- | --- |
| `AddManagedComputeDeployment(name, model)` / `(name, hfId, version, template, accelerator?)` | Adds the child resource. Validates the name and template up front, and throws under `RunAsFoundryLocal()`. |
| `WithDeploymentTemplate`, `WithInstances`, `WithDeploymentName`, `WithProperties` | Tune the recipe. The accelerator type always follows the template. |
| `FoundryManagedComputeModel.HuggingFace.{Publisher}.{Model}`, `.All`, `.Find(id)` | Typed catalog generated from the `azure-huggingface` registry ([`tools/GenCatalog`](../tools/GenCatalog)). |
| `CognitiveServicesManagedComputeDeployment` | Azure.Provisioning construct, until the SDK ships a typed one. |

## Bicep

The deployment is emitted as its **own module**. It references the account through `foundry.outputs.name` and declares `parent: foundry`. Because it is a separate module, `PublishAsExisting`/`RunAsExisting` on the account work unchanged, and GPU deployments don't hold up the account module. They take ~20 minutes to reach `Succeeded` on 1×A100 (measured in Phase B). Outputs: `resourceId`, `name`. The resource ID is deliberately not named `id`. In run mode, Aspire probes a cached `id` output with `GenericResource.GetAsync`, which can't resolve an api-version for this child type, because the resource provider doesn't list it. That threw and failed provisioning on every run after the first. Without an `id` output Aspire skips the probe, so if you delete the deployment outside Aspire, also clear its cached state.

## Parent relationship and `WaitFor`

The deployment is nested under the account in the dashboard through a `ResourceRelationshipAnnotation` (`WithParentRelationship`). It deliberately does **not** implement `IResourceWithParent`, and it exposes the account through its own `Parent` property instead.

The reason is how Aspire's run-mode provisioner reports state. When an Azure resource finishes provisioning, it copies that state to every `IResourceWithParent` descendant. Standard deployments are provisioned inside the account module, so that is correct for them. A managed compute deployment is provisioned by its own module, ~20 minutes after the account. As a descendant, it was marked `Running` when the account finished, and `WaitFor(chat)` released the web app before any GPU was ready. The Phase B e2e run found this; `ResourceTests.AccountStateIsNotPropagatedToTheDeployment` guards it. The upstream fix is to skip separately provisioned `IAzureResource` children in that propagation: [microsoft/aspire#22886](https://github.com/microsoft/aspire/issues/22886).

## Connection information

The connection string is the account's connection string plus `;Deployment={name}`. This is identical to `FoundryDeploymentResource`, so `Aspire.Azure.AI.Extensions.OpenAI` (`AddAzureOpenAIClient("chat").AddChatClient()`) works unchanged (verified offline by `ClientIntegrationTests`). Connection properties add `ModelName`, `Format=HuggingFace`, `Version`, `Deployment` and `OpenAIBaseUri`.

## Roles

Compute that references the deployment receives the account's default data-plane roles (Cognitive Services User and Cognitive Services OpenAI User) on the parent account. This uses a `ReferenceRoleAssignmentAnnotation` (`ASPIREAZURE003`), the same mechanism Foundry hosted agents use. In run mode, the developer identity already receives these roles on the account.

## Catalog generation

`tools/GenCatalog` reads the public `azure-huggingface` registry: model assets (`HuggingFaceId`, task, version) and the deployment templates named `{model}--{context}-{vendor}-{[N x]gpu}`. It then emits `FoundryManagedComputeModel.HuggingFace.Generated.cs`. Templates map to accelerators as follows:

| Template suffix | Accelerator |
| --- | --- |
| `nvidia-a100` | `A100_80GB` |
| `nvidia-h100` | `H100_80GB` (inferred) |
| `nvidia-h200` | `H200_141GB` |
| `amd-mi300x` | `MI300_192GB` |

The default template prefers the fewest GPUs, then A100 > H100 > H200 > MI300X, which favors the most widely available quota. CPU and T4 templates are skipped (see [gaps](gaps.md)).

## Cost and safety

- GPU deployments bill per hour while they exist. The samples make them opt-in (`ManagedCompute:AllowGpuDeployment`) and document teardown.
- There is no on-demand scale-to-zero. `WithInstances(0)` is accepted by ARM, but it is a dormant mode: inference returns 404 and scaling back to 1 took ~35 minutes (spike S4). Delete deployments you aren't using.
- CI never has Azure credentials and never provisions anything.
- Repository hygiene: no environment identifiers in source; Azure settings live in user secrets; gitleaks with custom rules runs in CI; [`tools/redact.ps1`](../tools/redact.ps1) scrubs logs before they are shared.
