# AI Chat with Custom Data

This project is an AI chat application that demonstrates how to chat with custom data using an AI language model. Please note that this template is currently in an early preview stage. If you have feedback, please take a [brief survey](https://aka.ms/dotnet-chat-templatePreview2-survey).

>[!NOTE]
> Before running this project you need to configure the API keys or endpoints for the providers you have chosen. See below for details specific to your choices.

### Prerequisites
To use Azure OpenAI or Azure AI Search, you need an Azure account. If you don't already have one, [create an Azure account](https://azure.microsoft.com/free/).

### Known Issues

#### Errors running Ollama or Docker

A recent incompatibility was found between Ollama and Docker Desktop. This issue results in runtime errors when connecting to Ollama, and the workaround for that can lead to Docker not working for Aspire projects.

This incompatibility can be addressed by upgrading to Docker Desktop 4.41.1. See [ollama/ollama#9509](https://github.com/ollama/ollama/issues/9509#issuecomment-2842461831) for more information and a link to install the version of Docker Desktop with the fix.

# Configure the AI Model Provider

## Foundry managed compute (this prototype)

This sample began as the pristine output of `dotnet new aichatweb --provider azureopenai --vector-store local --aspire`. That output is a separate commit, so `git diff` against it shows exactly what changed:

- The AppHost uses Aspire 17 with `AddFoundry("foundry")`, which creates one Foundry (AIServices) account.
- `chat` is a **managed compute deployment**: an open-weight Hugging Face model served on dedicated GPUs. It's created with `AddManagedComputeDeployment` from `src/Aspire.Hosting.Foundry.ManagedCompute`.
- `embeddings` is a standard `text-embedding-3-small` deployment (GlobalStandard) on the same account.
- The web app uses `Aspire.Azure.AI.Extensions.OpenAI`. Both clients target the account's `/openai/v1` endpoint and use Entra ID; no keys are involved.

### Configuration (user secrets only, never committed)

```bash
cd AIChatWeb.AppHost
dotnet user-secrets set Azure:SubscriptionId <your-subscription-id>
dotnet user-secrets set Azure:Location eastus2
dotnet user-secrets set Azure:ResourceGroup <your-resource-group>   # optional

# Opt in to the paid GPU deployment (default: false)
dotnet user-secrets set ManagedCompute:AllowGpuDeployment true
# Optional overrides
dotnet user-secrets set ManagedCompute:ChatModel google/gemma-4-26B-A4B-it
dotnet user-secrets set ManagedCompute:ChatTemplate <deployment-template-name>
```

| Key | Default | Meaning |
| --- | --- | --- |
| `ManagedCompute:AllowGpuDeployment` | `false` | When `false`, `chat` falls back to a standard serverless `gpt-4o-mini` deployment, so the app runs without GPUs. |
| `ManagedCompute:ChatModel` | `google/gemma-4-26B-A4B-it` | A Hugging Face ID or name from the generated catalog. Other candidates include `Qwen/Qwen3.8-27B`, `openai/gpt-oss-20b` and `ibm-granite/granite-4.2-30b`. |
| `ManagedCompute:ChatTemplate` | catalog default (1×A100) | Overrides the deployment template, for example to use a different GPU SKU or context length. |

> [!WARNING]
> **Cost.** Managed compute bills per GPU-hour for as long as the deployment exists, even when idle. A 1×A100 costs roughly $4 per hour. You also need managed compute GPU quota in the region you choose.

> [!NOTE]
> **First run takes ~20 minutes.** A GPU deployment takes about 20 minutes to reach `Succeeded` on 1×A100. The web app waits for `chat` (it shows as *Waiting* in the dashboard) until then. Later runs reuse the cached deployment and start in seconds. The default model was chosen from a four-model bake-off; see [`docs/spikes.md`](../../docs/spikes.md).

### Teardown

Aspire does not delete Azure resources when the AppHost stops. When you're done, delete the GPU deployment, or the whole resource group:

```bash
# Managed compute deployments are a separate child type, so use az rest
acct=$(az cognitiveservices account list -g <rg> --query "[0].id" -o tsv)
az rest --method get    --url "https://management.azure.com$acct/managedComputeDeployments?api-version=2026-11-01"
az rest --method delete --url "https://management.azure.com$acct/managedComputeDeployments/chat?api-version=2026-11-01"
# ...or delete everything
az group delete -n <rg> --yes --no-wait
```

Afterward, clear Aspire's cached provisioning state so the next run starts clean. The cache is the `Azure:Deployments:*` keys in `%USERPROFILE%\.aspire\secrets\<UserSecretsId>\Development.json` (`~/.aspire/secrets/...` on macOS and Linux), which `dotnet user-secrets list` doesn't show. Delete the file, or just the `Azure:Deployments:chat:*` keys if you deleted only the GPU deployment. The deployment module doesn't output `id`, so Aspire won't detect a deployment you deleted manually (see [`docs/gaps.md`](../../docs/gaps.md)).

## Using Azure Provisioning

The project is set up to automatically provision Azure resources. When running the app for the first time, you will be prompted to provide Azure configuration values. For detailed instructions, see the [Local Provisioning documentation](https://learn.microsoft.com/dotnet/aspire/azure/local-provisioning#configuration).


# Running the application

## Using Visual Studio

1. Open the `.sln` file in Visual Studio.
2. Press `Ctrl+F5` or click the "Start" button in the toolbar to run the project.

## Using Visual Studio Code

1. Open the project folder in Visual Studio Code.
2. Install the [C# Dev Kit extension](https://marketplace.visualstudio.com/items?itemName=ms-dotnettools.csdevkit) for Visual Studio Code.
3. Once installed, Open the `Program.cs` file in the AIChatWeb.AppHost project.
4. Run the project by clicking the "Run" button in the Debug view.

## Trust the localhost certificate

Several Aspire templates include ASP.NET Core projects that are configured to use HTTPS by default. If this is the first time you're running the project, an exception might occur when loading the Aspire dashboard. This error can be resolved by trusting the self-signed development certificate with the .NET CLI.

See [Troubleshoot untrusted localhost certificate in Aspire](https://learn.microsoft.com/dotnet/aspire/troubleshooting/untrusted-localhost-certificate) for more information.

# Updating JavaScript dependencies

This template leverages JavaScript libraries to provide essential functionality. These libraries are located in the wwwroot/lib folder of the AIChatWeb.Web project. For instructions on updating each dependency, please refer to the README.md file in each respective folder.

# Learn More
To learn more about development with .NET and AI, check out the following links:

* [AI for .NET Developers](https://learn.microsoft.com/dotnet/ai/)
