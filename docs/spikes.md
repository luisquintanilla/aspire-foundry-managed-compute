# Spike results

The spikes de-risk the design before any money is spent. Environment identifiers are deliberately omitted. "Paid" spikes need a live GPU deployment and run in Phase B, after explicit approval, in a throwaway resource group that is deleted afterward.

| # | Question | Status | Finding |
| --- | --- | --- | --- |
| S0 | Which Aspire version to pin? | Done | `Aspire.Hosting.AppHost` 17.0.0 and `Aspire.Hosting.Foundry` 17.0.0-preview.1.26567.5. Aspire 17 AppHosts use `Microsoft.NET.Sdk` plus `Aspire.Hosting.AppHost`; `Aspire.AppHost.Sdk` is deprecated (ASPIRE012). .NET projects are added with `AddDotnetProject` from `Aspire.Hosting.Dotnet`. |
| S1 | Is `acceleratorType` required, and what is its source? | Mostly done | The authenticated registry template endpoint returns `acceleratorMaps`: single-A100 templates map to `A100_80GB` × 1, `mi300x` to `MI300_192GB`, `h200` to `H200_141GB`, and `2xa100` has count 2. CPU and T4 templates have no map. The template-name suffix encodes the accelerator, so the anonymous catalog suffices and the library always sends `acceleratorType`. Whether ARM would derive it on its own is unverified (paid). `H100_80GB` is inferred. |
| S2 | Is there a typed `managedComputeDeployments` in Azure.Provisioning? | Done | No, not in `Azure.Provisioning.CognitiveServices` 1.2.0 or 1.3.0-beta.1. The library defines `CognitiveServicesManagedComputeDeployment`. |
| S3 | Is re-PUT of an unchanged deployment idempotent and fast? | Pending (paid) | |
| S4 | Is scale-to-0 supported? | Pending (paid) | Docs-only answer is insufficient; verify against a live deployment. |
| S5 | What is the inference URL shape? | Pending (paid) | Expected `{aiFoundryApiEndpoint}openai/v1` (exposed as `OpenAIBaseUri`). The client integration normalizes the account `Endpoint` to `/openai/v1/`; confirm both hosts route to the managed deployment. |
| S6 | Is Foundry User needed beyond the parent's default roles? | Pending (paid) | Referencing compute currently gets Cognitive Services User and Cognitive Services OpenAI User. |
| S7 | Which api-version validates in Bicep? | Done | `2026-11-01` (GA) and a preview both exist. The provider does not list the child type (normal for child types). `locations/managedComputeUsages` and `managedComputeCapacities` exist. Bicep reports BCP081 (no published types), but the emitted modules compile with `az bicep build`. |
| S8 | Does provisioning tolerate a ~60-minute ARM deployment? | Pending (paid) | |
| S9 | Does the Aspire team agree on placement and naming? | Not started | A design issue on microsoft/aspire is Phase B and needs explicit go-ahead. |
| S10 | Does `/openai/v1` on managed compute support the Responses API? | De-risked | Not needed by the sample: `Aspire.Azure.AI.Extensions.OpenAI`'s `AddChatClient()` uses Chat Completions (`GetChatClient(deployment).AsIChatClient()`). Still worth checking live. |
| S11 | Does tool calling (`UseFunctionInvocation` + search tool) work with the model's serving recipe? | Pending (paid) | This informs the chat-model choice (bake-off on 1×A100). |
| S12 | Does the Aspire OpenAI client consume the connection string unchanged? | Done (offline) | Yes. `ClientIntegrationTests` resolves an `IChatClient` from `Endpoint=…;EndpointAIInference=…;Deployment=…` and binds it to the deployment name. The web project's only change is the connection names. |
