using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ComfyOrchestrator.Application.Features.Pipelines;

public static class PipelineHashCalculator
{
    public const string HashVersion = "v1";

    /// <summary>
    /// Computes a deterministic SHA-256 input cache key for a single node.
    /// Follows bypassed pass-through nodes automatically via the caller-provided resolvedInputs map.
    /// Includes a fresh nonce whenever a template node uses a random/unset seed so random runs never hit stale cache.
    /// </summary>
    public static string ComputeNodeInputHash(
        PipelineNodeDto node,
        string? templateSha256,
        IReadOnlyDictionary<string, string> resolvedUpstreamInputs,
        bool hasRandomSeed,
        string? runNonce = null)
    {
        var sb = new StringBuilder();
        sb.Append(HashVersion).Append('|');
        sb.Append(node.Type).Append('|');
        sb.Append(string.IsNullOrWhiteSpace(templateSha256) ? "none" : templateSha256.Trim().ToLowerInvariant()).Append('|');
        sb.Append(node.Bypass ? "bypass:1" : "bypass:0").Append('|');

        // Canonical sorted inline params
        var paramsObj = new JsonObject();
        foreach (var (k, v) in node.Params.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            paramsObj[k] = v?.DeepClone();
        }
        sb.Append(CanonicalizeJson(paramsObj)).Append('|');

        // Canonical sorted resolved upstream inputs (port -> asset/clip sha256 or literal value)
        foreach (var (port, val) in resolvedUpstreamInputs.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            sb.Append(port).Append(':').Append(val).Append(';');
        }
        sb.Append('|');

        if (hasRandomSeed)
        {
            sb.Append("NO_CACHE:").Append(runNonce ?? Guid.CreateVersion7().ToString("N"));
        }
        else if (node.Params.TryGetValue("seed", out var seedVal) && seedVal is not null)
        {
            sb.Append("seed:").Append(CanonicalizeJson(seedVal));
        }
        else
        {
            sb.Append("seed:none");
        }

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToHexStringLower(bytes);
    }

    public static bool IsRandomSeedNode(
        PipelineNodeDto node,
        bool templateHasSeedBinding,
        IReadOnlyDictionary<string, string> resolvedUpstreamInputs)
    {
        if (node.Type != PipelineNodeTypes.TemplateRun || !templateHasSeedBinding)
            return false;

        if (resolvedUpstreamInputs.ContainsKey("seed"))
            return false;

        if (!node.Params.TryGetValue("seed", out var seedNode) || seedNode is null)
            return true;

        if (seedNode is JsonValue jv && jv.TryGetValue<string>(out var s))
            return string.IsNullOrWhiteSpace(s) || s.Equals("random", StringComparison.OrdinalIgnoreCase);

        return false;
    }

    public static string CanonicalizeJson(JsonNode? node)
    {
        if (node is null) return "null";

        switch (node)
        {
            case JsonObject obj:
            {
                var sb = new StringBuilder();
                sb.Append('{');
                var first = true;
                foreach (var (k, v) in obj.OrderBy(kv => kv.Key, StringComparer.Ordinal))
                {
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append(JsonSerializer.Serialize(k));
                    sb.Append(':');
                    sb.Append(CanonicalizeJson(v));
                }
                sb.Append('}');
                return sb.ToString();
            }
            case JsonArray arr:
            {
                var sb = new StringBuilder();
                sb.Append('[');
                for (var i = 0; i < arr.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(CanonicalizeJson(arr[i]));
                }
                sb.Append(']');
                return sb.ToString();
            }
            default:
                return node.ToJsonString();
        }
    }
}
