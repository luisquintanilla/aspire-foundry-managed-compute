// Generates FoundryManagedComputeModel.HuggingFace.Generated.cs from the public (anonymous) Microsoft Foundry model
// catalog. Only models in the azure-huggingface registry that offer "Managed Compute" and have at least one GPU
// deployment template are emitted.
//
// Usage: dotnet run --project tools/GenCatalog [-- <output .cs path>]

using System.Globalization;
using System.Net;
using System.Security;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

const string CatalogUrl = "https://ai.azure.com/api/eastus/ux/v1.0/entities/crossRegion";
const string Registry = "azure-huggingface";

var output = args.Length > 0
    ? args[0]
    : Path.Combine(FindRepoRoot(), "src", "Aspire.Hosting.Foundry.ManagedCompute", "FoundryManagedComputeModel.HuggingFace.Generated.cs");

using var http = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All });
var entities = await FetchAllAsync(http);
if (entities.Count == 0)
{
    throw new InvalidOperationException("The catalog returned no models; refusing to overwrite the generated file.");
}

var models = new List<Model>();
var skipped = new List<string>();
foreach (var e in entities)
{
    var name = e["annotations"]?["name"]?.GetValue<string>();
    var version = e["properties"]?["version"]?.ToString();
    var tags = e["annotations"]?["tags"] as JsonObject;
    var hubId = tags?["huggingface_model_id"]?.GetValue<string>();
    if (name is null || version is null || hubId is null)
    {
        skipped.Add($"{name ?? "?"} (missing name/version/hub id)");
        continue;
    }

    var templates = (e["properties"]?["allowedDeploymentTemplates"] as JsonArray ?? [])
        .Select(t => t?.GetValue<string>())
        .OfType<string>()
        .Select(TemplateName)
        .OfType<string>()
        .Select(Template.FromName)
        .OfType<Template>()
        .OrderBy(t => t.Name, StringComparer.Ordinal)
        .ToList();

    if (templates.Count == 0)
    {
        skipped.Add($"{name} (no GPU managed compute templates)");
        continue;
    }

    models.Add(new Model(
        name,
        version,
        hubId,
        tags?["task"]?.GetValue<string>(),
        tags?["summary"]?.GetValue<string>(),
        tags?["license"]?.GetValue<string>(),
        tags?["textContextWindow"]?.GetValue<string>(),
        templates,
        PickDefault(templates)));
}

File.WriteAllText(output, Generate(models.DistinctBy(m => m.Name).OrderBy(m => m.HubId, StringComparer.OrdinalIgnoreCase).ToList()));
Console.WriteLine($"Wrote {models.Count} models to {Path.GetFileName(output)} ({skipped.Count} skipped).");
foreach (var s in skipped)
{
    Console.WriteLine($"  skipped: {s}");
}

static async Task<List<JsonObject>> FetchAllAsync(HttpClient http)
{
    var all = new List<JsonObject>();
    string? token = null;
    do
    {
        var request = new JsonObject
        {
            ["resourceIds"] = new JsonArray(new JsonObject { ["resourceId"] = Registry, ["entityContainerType"] = "Registry" }),
            ["indexEntitiesRequest"] = new JsonObject
            {
                ["filters"] = new JsonArray(
                    Filter("type", "eq", "models"),
                    Filter("kind", "eq", "Versioned"),
                    Filter("annotations/archived", "ne", "true"),
                    Filter("labels", "eq", "latest"),
                    Filter("annotations/tags/deploymentOptions", "contains", "Managed Compute")),
                ["freeTextSearch"] = "",
                ["order"] = new JsonArray(new JsonObject { ["field"] = "properties/name", ["direction"] = "Asc" }),
                ["pageSize"] = 100,
                ["facets"] = new JsonArray(),
                ["includeTotalResultCount"] = false,
                ["searchBuilder"] = "AppendPrefix",
            },
        };
        if (token is not null)
        {
            request["indexEntitiesRequest"]!["continuationToken"] = token;
        }

        JsonNode? response = null;
        for (var attempt = 1; ; attempt++)
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, CatalogUrl)
            {
                Content = new StringContent(request.ToJsonString(), Encoding.UTF8, "application/json"),
            };
            message.Headers.Add("User-Agent", "AzureAiStudio");
            using var result = await http.SendAsync(message);
            var body = await result.Content.ReadAsStringAsync();
            if (result.IsSuccessStatusCode)
            {
                response = JsonNode.Parse(body);
                break;
            }

            if (attempt >= 5 || ((int)result.StatusCode < 500 && result.StatusCode != HttpStatusCode.TooManyRequests))
            {
                throw new HttpRequestException($"Catalog request failed: {(int)result.StatusCode} {body[..Math.Min(500, body.Length)]}");
            }

            await Task.Delay(TimeSpan.FromSeconds(2 * attempt));
        }

        var page = response?["indexEntitiesResponse"];
        all.AddRange((page?["value"] as JsonArray ?? []).OfType<JsonObject>());
        var next = page?["continuationToken"]?.GetValue<string>();
        token = string.IsNullOrEmpty(next) || next == token ? null : next;
    }
    while (token is not null);

    return all;

    static JsonObject Filter(string field, string op, string value)
        => new() { ["field"] = field, ["operator"] = op, ["values"] = new JsonArray(value) };
}

static string? TemplateName(string assetId)
{
    var m = Regex.Match(assetId, "/deploymenttemplates/([^/]+)");
    return m.Success ? m.Groups[1].Value : null;
}

// Prefer the fewest GPUs, then the cheapest accelerator.
static string PickDefault(List<Template> templates)
{
    string[] preference = ["A100_80GB", "H100_80GB", "H200_141GB", "MI300_192GB"];
    return templates
        .OrderBy(t => t.Count)
        .ThenBy(t => Array.IndexOf(preference, t.AcceleratorType))
        .ThenBy(t => t.Name, StringComparer.Ordinal)
        .First().Name;
}

static string Generate(List<Model> models)
{
    var sb = new StringBuilder();
    sb.AppendLine("// <auto-generated>");
    sb.AppendLine("// Generated by tools/GenCatalog from the public Microsoft Foundry model catalog. Do not edit.");
    sb.AppendLine("// Accelerator types are inferred from template names; see docs/gaps.md.");
    sb.AppendLine("// </auto-generated>");
    sb.AppendLine("#nullable enable");
    sb.AppendLine();
    sb.AppendLine("namespace Aspire.Hosting.Foundry;");
    sb.AppendLine();
    sb.AppendLine("public partial class FoundryManagedComputeModel");
    sb.AppendLine("{");
    sb.AppendLine("    /// <summary>Hugging Face models available on Microsoft Foundry managed compute.</summary>");
    sb.AppendLine("    public static partial class HuggingFace");
    sb.AppendLine("    {");

    var allFields = new List<string>();
    var first = true;
    foreach (var group in models.GroupBy(m => m.HubId.Split('/')[0], StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
    {
        var className = Identifier(group.Key);
        if (!first)
        {
            sb.AppendLine();
        }

        first = false;
        sb.AppendLine(CultureInfo.InvariantCulture, $"        /// <summary>Models published by <c>{Xml(group.Key)}</c> on the Hugging Face Hub.</summary>");
        sb.AppendLine(CultureInfo.InvariantCulture, $"        public static class {className}");
        sb.AppendLine("        {");

        var used = new HashSet<string>(StringComparer.Ordinal) { className };
        var firstModel = true;
        foreach (var m in group)
        {
            var field = Identifier(m.HubId.Split('/', 2)[1]);
            var unique = field;
            for (var i = 2; !used.Add(unique); i++)
            {
                unique = $"{field}_{i}";
            }

            allFields.Add($"{className}.{unique}");
            if (!firstModel)
            {
                sb.AppendLine();
            }

            firstModel = false;
            sb.AppendLine("            /// <summary>");
            sb.AppendLine(CultureInfo.InvariantCulture, $"            /// <c>{Xml(m.HubId)}</c>{(m.Summary is null ? "" : ": " + Xml(m.Summary))}");
            sb.AppendLine("            /// </summary>");
            var details = new[]
            {
                m.Task is null ? null : $"Task: {m.Task}.",
                m.Context is null ? null : $"Context window: {m.Context} tokens.",
                m.License is null ? null : $"License: {m.License}.",
                $"Default template: <c>{Xml(m.Default)}</c>.",
            }.OfType<string>();
            sb.AppendLine(CultureInfo.InvariantCulture, $"            /// <remarks>{Xml(string.Join(" ", details)).Replace("&lt;c&gt;", "<c>").Replace("&lt;/c&gt;", "</c>")}</remarks>");
            sb.AppendLine(CultureInfo.InvariantCulture, $"            public static readonly FoundryManagedComputeModel {unique} = new()");
            sb.AppendLine("            {");
            sb.AppendLine(CultureInfo.InvariantCulture, $"                Name = {Str(m.Name)},");
            sb.AppendLine(CultureInfo.InvariantCulture, $"                Version = {Str(m.Version)},");
            sb.AppendLine(CultureInfo.InvariantCulture, $"                HuggingFaceId = {Str(m.HubId)},");
            if (m.Task is not null)
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"                Task = {Str(m.Task)},");
            }

            sb.AppendLine(CultureInfo.InvariantCulture, $"                DefaultDeploymentTemplate = {Str(m.Default)},");
            sb.AppendLine("                DeploymentTemplates =");
            sb.AppendLine("                [");
            foreach (var t in m.Templates)
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"                    new({Str(t.Name)}, {Str(t.AcceleratorType)}, {t.Count}),");
            }

            sb.AppendLine("                ],");
            sb.AppendLine("            };");
        }

        sb.AppendLine("        }");
    }

    sb.AppendLine();
    sb.AppendLine("        /// <summary>All generated Hugging Face models.</summary>");
    sb.AppendLine("        public static IReadOnlyList<FoundryManagedComputeModel> All { get; } =");
    sb.AppendLine("        [");
    foreach (var f in allFields)
    {
        sb.AppendLine(CultureInfo.InvariantCulture, $"            {f},");
    }

    sb.AppendLine("        ];");
    sb.AppendLine("    }");
    sb.AppendLine("}");
    return sb.ToString();
}

// "gemma-4-26B-A4B-it" -> "Gemma4_26B_A4B_It"; "ibm-granite" -> "IbmGranite".
static string Identifier(string value)
{
    var parts = Regex.Split(value, "[^A-Za-z0-9]+").Where(p => p.Length > 0)
        .Select(p => p.Any(char.IsLower) || p.All(char.IsLetter) && p.Length > 2
            ? char.ToUpperInvariant(p[0]) + p[1..].ToLowerInvariant()
            : p);
    var sb = new StringBuilder();
    foreach (var p in parts)
    {
        if (sb.Length > 0 && (char.IsDigit(sb[^1]) || char.IsUpper(sb[^1])) && (char.IsDigit(p[0]) || char.IsUpper(p[0])))
        {
            sb.Append('_');
        }

        sb.Append(p);
    }

    var id = sb.ToString();
    return id.Length == 0 || char.IsDigit(id[0]) ? "_" + id : id;
}

static string Str(string value) => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

static string Xml(string value) => SecurityElement.Escape(value.ReplaceLineEndings(" "));

static string FindRepoRoot()
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
    {
        if (File.Exists(Path.Combine(dir.FullName, "aspire-foundry-managed-compute.slnx")))
        {
            return dir.FullName;
        }
    }

    throw new InvalidOperationException("Could not find the repository root; pass the output path explicitly.");
}

record Model(string Name, string Version, string HubId, string? Task, string? Summary, string? License, string? Context, List<Template> Templates, string Default);

record Template(string Name, string AcceleratorType, int Count)
{
    // Keep in sync with FoundryManagedComputeDeploymentTemplate.FromName.
    public static Template? FromName(string name)
    {
        var m = Regex.Match(name, @"-(?:(?:nvidia|amd)-)?(?:(?<count>\d+)x)?(?<gpu>a100|h100|h200|mi300x)$", RegexOptions.IgnoreCase);
        if (!m.Success)
        {
            return null;
        }

        var type = m.Groups["gpu"].Value.ToLowerInvariant() switch
        {
            "a100" => "A100_80GB",
            "h100" => "H100_80GB",
            "h200" => "H200_141GB",
            _ => "MI300_192GB",
        };
        return new(name, type, m.Groups["count"].Success ? int.Parse(m.Groups["count"].Value, CultureInfo.InvariantCulture) : 1);
    }
}
