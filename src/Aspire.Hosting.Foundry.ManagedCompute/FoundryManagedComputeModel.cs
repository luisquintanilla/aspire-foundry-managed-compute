using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Aspire.Hosting.Foundry;

/// <summary>
/// Describes an open model (e.g. from the Hugging Face Hub) that can be deployed to Microsoft Foundry managed compute.
/// </summary>
/// <remarks>
/// Upstream, these descriptors would live next to <c>FoundryModel</c> (e.g. <c>FoundryModel.HuggingFace.*</c>).
/// <c>FoundryModel</c> can't be extended from another assembly, so the prototype uses its own type.
/// </remarks>
[Experimental(FoundryManagedComputeDiagnostics.ExperimentalId)]
public partial class FoundryManagedComputeModel
{
    /// <summary>The default registry for Hugging Face models on Foundry.</summary>
    public const string HuggingFaceRegistry = "azure-huggingface";

    /// <summary>The registry model name, e.g. <c>google--gemma-4-26b-a4b-it</c>.</summary>
    public required string Name { get; init; }

    /// <summary>The registry model version.</summary>
    public required string Version { get; init; }

    /// <summary>The registry the model is published to.</summary>
    public string Registry { get; init; } = HuggingFaceRegistry;

    /// <summary>The Hugging Face Hub ID, e.g. <c>google/gemma-4-26B-A4B-it</c>, when known.</summary>
    public string? HuggingFaceId { get; init; }

    /// <summary>The catalog task, e.g. <c>chat-completion</c> or <c>embeddings</c>, when known.</summary>
    public string? Task { get; init; }

    /// <summary>The deployment templates that can serve this model.</summary>
    public IReadOnlyList<FoundryManagedComputeDeploymentTemplate> DeploymentTemplates { get; init; } = [];

    /// <summary>
    /// The template used when none is specified. Must be one of <see cref="DeploymentTemplates"/>.
    /// </summary>
    public string? DefaultDeploymentTemplate { get; init; }

    /// <summary>The model asset ID used by the ARM <c>properties.model</c> field.</summary>
    public string ModelUri => $"azureml://registries/{Registry}/models/{Name}/versions/{Version}";

    /// <summary>
    /// Builds the registry model name for a Hugging Face Hub ID, e.g. <c>google/gemma-4-26B-A4B-it</c> becomes
    /// <c>google--gemma-4-26b-a4b-it</c>.
    /// </summary>
    /// <param name="huggingFaceId">The Hub ID.</param>
    public static string GetRegistryModelName(string huggingFaceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(huggingFaceId);
        return huggingFaceId.Trim().ToLowerInvariant().Replace("/", "--", StringComparison.Ordinal);
    }

    /// <summary>
    /// Resolves a deployment template by exact name or suffix (e.g. <c>256k-nvidia-a100</c>), following the
    /// rules of the <c>hf-azure</c> CLI. When <paramref name="nameOrSuffix"/> is <see langword="null"/>,
    /// returns the <see cref="DefaultDeploymentTemplate"/>.
    /// </summary>
    /// <param name="nameOrSuffix">An exact template name, or a suffix of one.</param>
    /// <exception cref="InvalidOperationException">Zero or several templates match.</exception>
    public FoundryManagedComputeDeploymentTemplate ResolveDeploymentTemplate(string? nameOrSuffix = null)
    {
        if (string.IsNullOrWhiteSpace(nameOrSuffix))
        {
            if (DefaultDeploymentTemplate is null)
            {
                throw new InvalidOperationException(
                    $"Model '{Name}' has no default deployment template; specify one with WithDeploymentTemplate(). " +
                    $"Available: {FormatTemplates()}.");
            }

            nameOrSuffix = DefaultDeploymentTemplate;
        }

        var exact = DeploymentTemplates.FirstOrDefault(t => string.Equals(t.Name, nameOrSuffix, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
        {
            return exact;
        }

        var prefixed = $"{Name.Replace('.', '-')}--{nameOrSuffix}";
        var matches = DeploymentTemplates
            .Where(t => string.Equals(t.Name, prefixed, StringComparison.OrdinalIgnoreCase)
                     || t.Name.EndsWith($"--{nameOrSuffix}", StringComparison.OrdinalIgnoreCase))
            .ToList();

        return matches.Count switch
        {
            1 => matches[0],
            0 => throw new InvalidOperationException(
                $"Deployment template '{nameOrSuffix}' was not found for model '{Name}'. Available: {FormatTemplates()}."),
            _ => throw new InvalidOperationException(
                $"Deployment template '{nameOrSuffix}' is ambiguous for model '{Name}'. Matches: {string.Join(", ", matches.Select(m => m.Name))}."),
        };
    }

    private string FormatTemplates()
        => DeploymentTemplates.Count == 0 ? "(none)" : string.Join(", ", DeploymentTemplates.Select(t => t.Name));

    /// <inheritdoc />
    public override string ToString() => $"{Name}@{Version}";

    public static partial class HuggingFace
    {
        /// <summary>
        /// Finds a generated model by Hugging Face Hub ID (e.g. <c>google/gemma-4-26B-A4B-it</c>) or registry name
        /// (e.g. <c>google--gemma-4-26b-a4b-it</c>), ignoring case.
        /// </summary>
        /// <param name="idOrName">The Hub ID or registry model name.</param>
        /// <returns>The model, or <see langword="null"/> if it is not in the generated catalog.</returns>
        public static FoundryManagedComputeModel? Find(string idOrName)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(idOrName);
            return All.FirstOrDefault(m =>
                string.Equals(m.HuggingFaceId, idOrName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(m.Name, idOrName, StringComparison.OrdinalIgnoreCase));
        }
    }
}

/// <summary>
/// A Foundry managed compute deployment template: the serving recipe (engine, context length, hardware) for a model.
/// </summary>
/// <param name="Name">The template name, e.g. <c>google--gemma-4-26b-a4b-it--256k-nvidia-a100</c>.</param>
/// <param name="AcceleratorType">The ARM accelerator type, e.g. <c>A100_80GB</c>.</param>
/// <param name="AcceleratorCount">GPUs per model instance.</param>
/// <param name="Registry">The registry that publishes the template.</param>
[Experimental(FoundryManagedComputeDiagnostics.ExperimentalId)]
public sealed partial record FoundryManagedComputeDeploymentTemplate(
    string Name,
    string AcceleratorType,
    int AcceleratorCount = 1,
    string Registry = FoundryManagedComputeModel.HuggingFaceRegistry)
{
    /// <summary>The template asset ID used by the ARM <c>properties.deploymentTemplate</c> field.</summary>
    public string Uri => $"azureml://registries/{Registry}/deploymenttemplates/{Name}/labels/latest";

    /// <summary>
    /// Creates a template, inferring the accelerator from its name suffix (e.g. <c>...--256k-nvidia-2xa100</c>
    /// is two <c>A100_80GB</c>). Returns <see langword="null"/> when the hardware is not a known managed compute GPU.
    /// </summary>
    /// <param name="name">The template name.</param>
    /// <param name="registry">The registry.</param>
    /// <remarks>
    /// The public model catalog does not expose accelerator metadata; the authoritative values live on the
    /// (authenticated) registry template asset. See <c>docs/gaps.md</c>.
    /// </remarks>
    public static FoundryManagedComputeDeploymentTemplate? FromName(string name, string registry = FoundryManagedComputeModel.HuggingFaceRegistry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var m = AcceleratorSuffix().Match(name);
        if (!m.Success)
        {
            return null;
        }

        var count = m.Groups["count"].Success ? int.Parse(m.Groups["count"].Value, System.Globalization.CultureInfo.InvariantCulture) : 1;
        var type = m.Groups["gpu"].Value.ToLowerInvariant() switch
        {
            "a100" => "A100_80GB",
            "h100" => "H100_80GB",
            "h200" => "H200_141GB",
            "mi300x" => "MI300_192GB",
            _ => null,
        };

        return type is null ? null : new(name, type, count, registry);
    }

    [GeneratedRegex(@"-(?:(?:nvidia|amd)-)?(?:(?<count>\d+)x)?(?<gpu>a100|h100|h200|mi300x)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AcceleratorSuffix();
}

internal static class FoundryManagedComputeDiagnostics
{
    public const string ExperimentalId = "ASPIREFOUNDRYMC001";
}
