# Spike results

The spikes de-risk the design before any money is spent. Environment identifiers are deliberately omitted. "Paid" spikes needed a live GPU deployment and ran in Phase B in a throwaway resource group (eastus2) that was deleted afterward, with at most one GPU deployment alive at a time.

| # | Question | Status | Finding |
| --- | --- | --- | --- |
| S0 | Which Aspire version to pin? | Done | `Aspire.Hosting.AppHost` 17.0.0 and `Aspire.Hosting.Foundry` 17.0.0-preview.1.26567.5. Aspire 17 AppHosts use `Microsoft.NET.Sdk` plus `Aspire.Hosting.AppHost`; `Aspire.AppHost.Sdk` is deprecated (ASPIRE012). .NET projects are added with `AddDotnetProject` from `Aspire.Hosting.Dotnet`. |
| S1 | Is `acceleratorType` required, and what is its source? | Done | The authenticated registry template endpoint returns `acceleratorMaps`: single-A100 templates map to `A100_80GB` × 1, `mi300x` to `MI300_192GB`, `h200` to `H200_141GB`, and `2xa100` has count 2. CPU and T4 templates have no map. **Live:** a PUT without `acceleratorType` succeeded and ARM reported `A100_80GB`, so ARM derives it from the template. The library still sends it (explicit, matches the CLI). `H100_80GB` is inferred. |
| S2 | Is there a typed `managedComputeDeployments` in Azure.Provisioning? | Done | No, not in `Azure.Provisioning.CognitiveServices` 1.2.0 or 1.3.0-beta.1. The library defines `CognitiveServicesManagedComputeDeployment`. |
| S3 | Is re-PUT of an unchanged deployment idempotent and fast? | Done | Yes. Re-PUT of an identical body returns in ~2 s and stays `Succeeded`; only `etag`/`lastModified` change. Aspire re-running its cached deployment is cheap. |
| S4 | Is scale-to-0 supported? | Done (dormant only) | ARM accepts `sku.capacity: 0` (`Updating`, then `Succeeded` after ~10 min). At capacity 0 inference returns 404 "No route found or no valid deployments to route to". Scaling 0→1 took ~35 min, longer than a fresh create. It is a manual dormant mode, **not** on-demand scale-to-zero. Whether billing stops at 0 was not verified. |
| S5 | What is the inference URL shape? | Done | Both `https://{account}.services.ai.azure.com/openai/v1` and `https://{account}.cognitiveservices.azure.com/openai/v1` route to the managed deployment by `model: <deployment name>`. The deployment exposes `properties.routes` with `chatCompletionsScoringPath: /openai/v1/chat/completions` and `managedDeploymentScoringPath: /managed-deployments/{name}/v1/chat/completions` (the latter also works). Tokens for both `https://ai.azure.com` and `https://cognitiveservices.azure.com` are accepted. `GET /openai/v1/models` lists the serverless catalog, not managed deployments. |
| S6 | Is Foundry User needed beyond the parent's default roles? | Done | No. Cognitive Services User plus Cognitive Services OpenAI User were sufficient for Chat Completions, Responses, streaming, and tools, both by hand and through the AIChatWeb e2e run. |
| S7 | Which api-version validates in Bicep? | Done | `2026-11-01` (GA) and a preview both exist. The provider does not list the child type (normal for child types). `locations/managedComputeUsages` and `managedComputeCapacities` exist. Bicep reports BCP081 (no published types), but the emitted modules compile with `az bicep build`. |
| S8 | Does provisioning tolerate a ~60-minute ARM deployment? | Done | Creates took ~19–21 min to `Succeeded` on 1×A100 (four models, eastus2); deletes took ~4–7.5 min. Aspire's run-mode provisioner waited through the full deployment without timing out. |
| S9 | Does the Aspire team agree on placement and naming? | In progress | Design issue filed as [microsoft/aspire#22912](https://github.com/microsoft/aspire/issues/22912); awaiting team feedback. |
| S10 | Does `/openai/v1` on managed compute support the Responses API? | Done | Yes, on all four bake-off models (see below). Granite's first call returned `incomplete` with empty text and its usage reports 0 tokens. The sample uses Chat Completions anyway. |
| S11 | Does tool calling (`UseFunctionInvocation` + search tool) work with the model's serving recipe? | Done | Yes on all four models; gpt-oss-20b's follow-up turn is flaky (see below). |
| S12 | Does the Aspire OpenAI client consume the connection string unchanged? | Done (offline) | Yes. `ClientIntegrationTests` resolves an `IChatClient` from `Endpoint=…;EndpointAIInference=…;Deployment=…` and binds it to the deployment name. The web project's only change is the connection names. |

## Chat-model bake-off (Phase B)

Each model was deployed alone on `GlobalManagedCompute` with 1×A100 80GB (~$3.95/h list) in eastus2, probed, and deleted before the next one started. The probes called `/openai/v1` with an Entra token. "Tool calling" means the model returned a `get_weather` tool call and then answered from the tool result on the follow-up turn. Time to first token (TTFT) and throughput come from one streamed ~300-token completion, so treat them as indicative.

| Model | Create → Succeeded | Chat Completions | Responses API | Tool calling | TTFT | Streaming tok/s |
| --- | --- | --- | --- | --- | --- | --- |
| `google/gemma-4-26B-A4B-it` | ~21 min | OK | OK | OK (call + follow-up) | ~0.8–1.2 s | ~134 |
| `Qwen/Qwen3.8-27B` | ~19 min | OK (content starts with `"\n\n"`) | OK | OK | 0.88 s | 45.6 |
| `openai/gpt-oss-20b` | ~20.5 min | OK (first call cold, ~20 s) | OK | Call OK; follow-up flaky (1 in 3 returned the tool-call JSON as text) | 0.83 s | 240 |
| `ibm-granite/granite-4.2-30b` | ~19.5 min | OK | First call `incomplete` with empty text, retries OK; usage reports 0 tokens | 3/3 OK | 0.93 s | 27.3 |

**Decision:** `google/gemma-4-26B-A4B-it` stays the sample default. It was reliable on every API, including the tool-calling round trip that the AIChatWeb search tool depends on, and fast enough for interactive chat. gpt-oss-20b is faster but its tool follow-up is unreliable. Qwen and Granite work but are noticeably slower on one A100. Any of them can be selected with `ManagedCompute:ChatModel`.

Total GPU time for the bake-off was ~2.6 GPU-hours (≤ ~$10.30 at list price), including ~45 minutes that one deployment spent at capacity 0 or scaling during S4.

## End-to-end: AIChatWeb on Azure (Phase B)

The `samples/AIChatWeb` AppHost ran with `ManagedCompute:AllowGpuDeployment=true` and the default chat model (gemma-4-26B-A4B-it) against a fresh account in eastus2.

- **First run:** the account and the `embeddings` deployment were ready in a few minutes. The `chat` managed compute deployment took ~21 minutes. After the fix below, the web app stayed `Waiting` until `chat` was `Running`.
- **Later runs:** Aspire reuses the cached deployment state, so `chat` is ready in seconds. When the cache was cleared, Aspire re-PUT the unchanged deployment, which ARM accepted in ~4 seconds.
- **Ingestion:** both sample documents (the PDF and the Markdown file) were embedded with `text-embedding-3-small`. This first failed with throttling until the embeddings capacity was raised (see below).
- **Chat with search:** "What should I put in an emergency survival kit?" called the search tool and returned a grounded answer with PDF citations. It correctly said the documents don't specify water per person. In a new chat, "How long does the GPS watch battery last?" searched and cited `Example_GPS_Watch.md`. Gemma sometimes answered follow-up questions in the same chat from the earlier results without searching again.
- **GPU time:** ~41 minutes (≈ $2.70 at list price), from creation to confirmed deletion.

The run found three problems, all fixed in this repo:

1. **`WaitFor(chat)` released ~20 minutes early.** Aspire's run-mode provisioner copies an account's state to every `IResourceWithParent` descendant, so `chat` was shown as `Running` when the account finished. The deployment now uses `WithParentRelationship` and its own `Parent` property. Regression test: `AccountStateIsNotPropagatedToTheDeployment`. Upstream: [microsoft/aspire#22886](https://github.com/microsoft/aspire/issues/22886).
2. **Restarting the AppHost failed with "Invalid resource type …/managedComputeDeployments".** Aspire's drift probe reads a cached `id` output and calls `GenericResource.GetAsync`, which can't resolve an api-version for this child type and throws an exception that isn't caught. The module now outputs `resourceId` instead of `id`, which opts out of the probe. The trade-off: if you delete the deployment outside Aspire, clear its cached state (see the sample README). Regression assertion in `BicepTests`. Upstream: [microsoft/aspire#22887](https://github.com/microsoft/aspire/issues/22887).
3. **Ingestion was throttled.** Aspire's `AddDeployment` defaults to capacity 1 (1K tokens per minute). The sample now sets `SkuCapacity = 50` on the embeddings and fallback chat deployments.

The resource group was deleted at the end, and no managed compute deployments remained in the subscription.