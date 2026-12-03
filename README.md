# aspire-foundry-managed-compute

> [!WARNING]
> **Prototype. Not supported, not published to NuGet, API will change.** This repo explores how
> [Microsoft Foundry managed compute](https://learn.microsoft.com/azure/ai-foundry/) deployments of open
> (Hugging Face) models could be exposed as a native [Aspire](https://aspire.dev) resource. The intent is to
> upstream the design to `Aspire.Hosting.Foundry`.

> [!CAUTION]
> **Managed compute deployments run on dedicated GPUs and bill by the hour for as long as they exist, even
> when idle** (for example, one A100 80GB is several US dollars per hour). Nothing in this repo creates a GPU
> deployment unless you explicitly opt in. **Delete the deployment (or the whole resource group) when you are
> done** — see [Teardown](#teardown).

## What it does

```csharp
var foundry = builder.AddFoundry("foundry");

// Open model from the Hugging Face catalog, deployed to Foundry managed compute (1x A100 by default).
var chat = foundry.AddManagedComputeDeployment("chat",
    FoundryManagedComputeModel.HuggingFace.Google.Gemma4_26B_A4B_It);

// Standard (serverless) deployments keep working side by side on the same account.
var embeddings = foundry.AddDeployment("embeddings", FoundryModel.OpenAI.TextEmbedding3Small);

builder.AddProject<Projects.Web>("web")
    .WithReference(chat)          // same connection-string shape as AddDeployment
    .WithReference(embeddings);
```

- **Resource:** `FoundryManagedComputeDeploymentResource` is a child of Aspire's `FoundryResource` and emits a
  `Microsoft.CognitiveServices/accounts/managedComputeDeployments@2026-11-01` (sku `GlobalManagedCompute`) in its own
  Bicep module.
- **Catalog:** `FoundryManagedComputeModel.HuggingFace.*` is generated from the public Foundry catalog
  (`azure-huggingface` registry) by [`tools/GenCatalog`](tools/GenCatalog). Each entry carries its version and the
  deployment templates (context length + GPU SKU) it supports.
- **Template / GPU selection:** `.WithDeploymentTemplate("128k-nvidia-2xa100")`, `.WithInstances(n)`,
  `.WithDeploymentName("...")`, `.WithProperties(...)`. Invalid templates fail at AppHost build time, listing valid
  options.
- **Escape hatch:** `foundry.AddManagedComputeDeployment(name, huggingFaceId, version, deploymentTemplate,
  acceleratorType?)` for models not (yet) in the generated catalog.
- **Clients:** the connection string matches standard Foundry deployments, so consumers use
  [`Aspire.Azure.AI.Extensions.OpenAI`](https://www.nuget.org/packages/Aspire.Azure.AI.Extensions.OpenAI)
  (`AddAzureOpenAIClient(...).AddChatClient()`) against the account's OpenAI v1 endpoint, with Entra ID only
  (no keys). Referencing compute resources get the account's data-plane roles.
- **Existing deployments:** `.PublishAsExisting(...)` / `.RunAsExisting(...)` reference rather than create.
- **Not supported:** `RunAsFoundryLocal()` (throws).

The [`hf-azure`](https://github.com/huggingface/hf-azure) CLI extension was used as a reference for template
naming and selection rules; it is never invoked at build or run time.

## Repo layout

| Path | What |
| --- | --- |
| [`src/Aspire.Hosting.Foundry.ManagedCompute`](src/Aspire.Hosting.Foundry.ManagedCompute) | Prototype hosting library (`[Experimental("ASPIREFOUNDRYMC001")]`). |
| [`tools/GenCatalog`](tools/GenCatalog) | Regenerates the Hugging Face catalog: `dotnet run --project tools/GenCatalog`. |
| [`tests/`](tests) | Unit tests (Bicep shape, connection info, validation, catalog). No Azure access needed. |
| [`samples/AIChatWeb`](samples/AIChatWeb) | `dotnet new aichatweb --aspire` template, switched to a managed compute chat model + standard embeddings. |
| [`samples/RawBicep`](samples/RawBicep) | Zero-dependency fallback using only `ConfigureInfrastructure` on stock Aspire. |
| [`repros/`](repros) | Single-file AppHosts reproducing two Aspire provisioning bugs found along the way (free to run). |
| [`docs/`](docs) | [Design](docs/design.md), [spike results](docs/spikes.md), [gaps for upstreaming](docs/gaps.md). |

## Build and test

Requires the .NET 10 SDK (library/tests) and .NET 11 SDK (sample web app).

```shell
dotnet build aspire-foundry-managed-compute.slnx
dotnet test --solution aspire-foundry-managed-compute.slnx
```

## Running the sample against Azure

See [`samples/AIChatWeb/README.md`](samples/AIChatWeb/README.md). In short: configure Azure via
[user secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets) (never in committed files), then opt in
to the GPU deployment with `ManagedCompute:AllowGpuDeployment=true`.

## Teardown

Managed compute bills until the deployment is deleted.

```shell
# Delete just the managed compute deployment
az rest --method delete --url "https://management.azure.com/subscriptions/<subscription>/resourceGroups/<resource-group>/providers/Microsoft.CognitiveServices/accounts/<account>/managedComputeDeployments/<deployment>?api-version=2026-11-01"

# Or delete everything the AppHost provisioned
az group delete --name <resource-group> --yes --no-wait
```

## Data hygiene (public repo)

- Never commit subscription/tenant IDs, resource group or account names, endpoints, emails, keys or tokens.
  Azure settings live in user secrets or environment variables only.
- Pipe any Azure CLI / log output through [`tools/redact.ps1`](tools/redact.ps1) before pasting it into docs or issues.
- CI runs [gitleaks](https://github.com/gitleaks/gitleaks) with [`.gitleaks.toml`](.gitleaks.toml) (default rules plus
  GUID / ARM ID / endpoint rules) and has **no Azure credentials**, so it can't create paid resources.

## License

[MIT](LICENSE)
