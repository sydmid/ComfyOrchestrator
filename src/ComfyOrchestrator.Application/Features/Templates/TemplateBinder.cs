using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Json.Path;

namespace ComfyOrchestrator.Application.Features.Templates;

public sealed record BoundWrite(string Address, JsonNode? OldValue, JsonNode? NewValue);

public sealed record BoundWorkflowResult(
    JsonObject Workflow,
    IReadOnlyList<BoundWrite> Writes,
    IReadOnlyDictionary<string, JsonNode?> ResolvedParams);

public sealed class TemplateBindException(string message) : Exception(message);

public static class TemplateBinder
{
    public static BoundWorkflowResult Bind(
        JsonObject workflowTemplate,
        WorkflowTemplateDescriptor descriptor,
        IReadOnlyDictionary<string, JsonNode?> parameters,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? mediaRefs = null)
    {
        var workflow = workflowTemplate.DeepClone().AsObject();
        var writes = new List<BoundWrite>();
        var resolved = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
        mediaRefs ??= new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

        // 1. Validate no unknown parameters
        var knownNames = descriptor.Bindings.Select(b => b.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var key in parameters.Keys)
        {
            if (!knownNames.Contains(key))
                throw new TemplateBindException($"Unknown parameter '{key}'.");
        }

        // 2. Apply constants
        if (descriptor.Constants is not null)
        {
            foreach (var c in descriptor.Constants)
            {
                var (addr, nodeObj, inputKey) = ResolveAddress(workflow, c.Ref, c.JsonPath);
                var inputs = nodeObj["inputs"]!.AsObject();
                var oldVal = inputs[inputKey]?.DeepClone();
                var newVal = c.Value?.DeepClone();
                inputs[inputKey] = newVal;
                writes.Add(new BoundWrite(addr, oldVal, newVal?.DeepClone()));
            }
        }

        // 3. Resolve & apply bindings
        foreach (var binding in descriptor.Bindings)
        {
            if (binding.Type == "media")
            {
                mediaRefs.TryGetValue(binding.Name, out var refs);
                refs ??= [];

                var min = binding.Media?.Cardinality?.Min ?? (binding.Required ? 1 : 0);
                var max = binding.Media?.Cardinality?.Max ?? 1;
                if (refs.Count < min)
                    throw new TemplateBindException($"Media binding '{binding.Name}' requires at least {min} asset(s).");
                if (refs.Count > max)
                    throw new TemplateBindException($"Media binding '{binding.Name}' allows at most {max} asset(s).");

                foreach (var target in binding.Targets)
                {
                    var idx = target.Index ?? 0;
                    if (idx >= refs.Count) continue;
                    var (addr, nodeObj, inputKey) = ResolveAddress(workflow, target.Ref, target.JsonPath);
                    var inputs = nodeObj["inputs"]!.AsObject();
                    var oldVal = inputs[inputKey]?.DeepClone();
                    var newVal = ApplyTransforms(JsonValue.Create(refs[idx]), target.Transforms);
                    inputs[inputKey] = newVal;
                    writes.Add(new BoundWrite(addr, oldVal, newVal?.DeepClone()));
                }
                continue;
            }

            JsonNode? rawValue;
            var hasExplicit = parameters.TryGetValue(binding.Name, out rawValue) && rawValue is not null;
            if (!hasExplicit)
            {
                if (binding.Default is not null)
                    rawValue = binding.Default.DeepClone();
                else if (binding.Required)
                    throw new TemplateBindException($"Required parameter '{binding.Name}' is missing.");
                else
                    continue; // Leave exported workflow value untouched
            }
            else
            {
                rawValue = rawValue!.DeepClone();
            }

            if (binding.Type == "seed" && rawValue is JsonValue jv && jv.TryGetValue<string>(out var s) &&
                s.Equals("random", StringComparison.OrdinalIgnoreCase))
            {
                // Enqueue should already materialise seeds, but if called directly in dry-run, pick deterministic-range random
                rawValue = JsonValue.Create(Random.Shared.NextInt64(0, 9_007_199_254_740_991L));
            }

            ValidateConstraints(binding, rawValue);
            resolved[binding.Name] = rawValue.DeepClone();

            foreach (var target in binding.Targets)
            {
                var (addr, nodeObj, inputKey) = ResolveAddress(workflow, target.Ref, target.JsonPath);
                var inputs = nodeObj["inputs"]!.AsObject();
                var oldVal = inputs[inputKey]?.DeepClone();
                var newVal = ApplyTransforms(rawValue.DeepClone(), target.Transforms);
                inputs[inputKey] = newVal;
                writes.Add(new BoundWrite(addr, oldVal, newVal?.DeepClone()));
            }
        }

        // 4. Evaluate computed ops
        if (descriptor.Computed is not null)
        {
            foreach (var comp in descriptor.Computed)
            {
                var computedOutputs = EvaluateComputed(comp, resolved);
                foreach (var target in comp.Targets)
                {
                    var fromKey = target.From ?? comp.Name;
                    if (!computedOutputs.TryGetValue(fromKey, out var val))
                        throw new TemplateBindException($"Computed '{comp.Name}' did not produce output '{fromKey}'.");

                    var (addr, nodeObj, inputKey) = ResolveAddress(workflow, target.Ref, target.JsonPath);
                    var inputs = nodeObj["inputs"]!.AsObject();
                    var oldVal = inputs[inputKey]?.DeepClone();
                    var newVal = ApplyTransforms(val?.DeepClone(), target.Transforms);
                    inputs[inputKey] = newVal;
                    writes.Add(new BoundWrite(addr, oldVal, newVal?.DeepClone()));
                }
            }
        }

        ShortenOutputPrefixes(workflow, writes);

        return new BoundWorkflowResult(workflow, writes, resolved);
    }

    public static (string Address, JsonObject NodeObj, string InputKey) ResolveAddress(
        JsonObject workflow,
        string? refStr,
        string? jsonPathStr)
    {
        if (!string.IsNullOrWhiteSpace(refStr))
        {
            var dot = refStr.IndexOf('.');
            if (dot <= 0 || dot == refStr.Length - 1)
                throw new TemplateBindException($"Invalid ref '{refStr}'. Expected '{{nodeId}}.{{inputKey}}'.");

            var nodeId = refStr[..dot];
            var inputKey = refStr[(dot + 1)..];
            if (workflow[nodeId] is not JsonObject nodeObj || nodeObj["inputs"] is not JsonObject inputs)
                throw new TemplateBindException($"Target node '{nodeId}' not found in workflow.");
            if (!inputs.ContainsKey(inputKey))
                throw new TemplateBindException($"Target input '{inputKey}' not found on node '{nodeId}'.");
            if (inputs[inputKey] is JsonArray)
                throw new TemplateBindException($"Target '{refStr}' is a node link, not a literal input.");

            return (refStr, nodeObj, inputKey);
        }

        if (!string.IsNullOrWhiteSpace(jsonPathStr))
        {
            var path = JsonPath.Parse(jsonPathStr);
            var eval = path.Evaluate(workflow);
            if (eval.Matches is not { Count: 1 })
                throw new TemplateBindException($"JsonPath '{jsonPathStr}' must match exactly 1 input (matched {eval.Matches?.Count ?? 0}).");

            var match = eval.Matches[0];
            if (match.Value is JsonArray)
                throw new TemplateBindException($"JsonPath '{jsonPathStr}' points to a node link, not a literal input.");

            // Location as JSON pointer is e.g. /2/inputs/width
            var ptr = match.Location?.AsJsonPointer();
            var segs = ptr?.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segs is null || segs.Length != 3 || segs[1] != "inputs")
                throw new TemplateBindException($"JsonPath '{jsonPathStr}' must resolve to a node's 'inputs' key.");

            var nodeIdSeg = UnescapePointer(segs[0]);
            var inputKeySeg = UnescapePointer(segs[2]);

            if (workflow[nodeIdSeg] is not JsonObject nodeObj)
                throw new TemplateBindException($"Node '{nodeIdSeg}' not found.");

            return (jsonPathStr, nodeObj, inputKeySeg);
        }

        throw new TemplateBindException("Target must specify either 'ref' or 'jsonPath'.");
    }

    private static string UnescapePointer(string seg)
        => seg.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);

    private static void ValidateConstraints(DescriptorBinding binding, JsonNode val)
    {
        var c = binding.Constraints;
        if (c is null) return;

        if (val is JsonValue jv)
        {
            if (jv.TryGetValue<double>(out var num))
            {
                if (c.Min.HasValue && num < c.Min.Value)
                    throw new TemplateBindException($"Parameter '{binding.Name}' value {num} is below min {c.Min.Value}.");
                if (c.Max.HasValue && num > c.Max.Value)
                    throw new TemplateBindException($"Parameter '{binding.Name}' value {num} exceeds max {c.Max.Value}.");
            }
            else if (jv.TryGetValue<string>(out var str))
            {
                if (c.MaxLength.HasValue && str.Length > c.MaxLength.Value)
                    throw new TemplateBindException($"Parameter '{binding.Name}' length {str.Length} exceeds maxLength {c.MaxLength.Value}.");
                if (!string.IsNullOrEmpty(c.Pattern) && !Regex.IsMatch(str, c.Pattern))
                    throw new TemplateBindException($"Parameter '{binding.Name}' does not match pattern '{c.Pattern}'.");
            }
        }

        if (c.Values is { Count: > 0 })
        {
            var rawJson = val.ToJsonString();
            if (!c.Values.Any(v => v.ToJsonString() == rawJson))
                throw new TemplateBindException($"Parameter '{binding.Name}' value {rawJson} is not in allowed enum values.");
        }
    }

    private static Dictionary<string, JsonNode?> EvaluateComputed(
        DescriptorComputed comp,
        IReadOnlyDictionary<string, JsonNode?> resolved)
    {
        return comp.Op switch
        {
            "frames" => EvalFrames(comp, resolved),
            "size" => EvalSize(comp, resolved),
            "format" => EvalFormat(comp, resolved),
            _ => throw new TemplateBindException($"Unknown computed op '{comp.Op}'.")
        };
    }

    private static Dictionary<string, JsonNode?> EvalFrames(DescriptorComputed comp, IReadOnlyDictionary<string, JsonNode?> resolved)
    {
        var durKey = comp.Inputs.GetValueOrDefault("duration") ?? "duration";
        var dur = GetDouble(resolved, durKey);
        var fps = comp.Args?["fps"]?.GetValue<double>() ?? 24.0;
        var snapMultiple = comp.Args?["snapMultiple"]?.GetValue<int>() ?? 1;
        var plus = comp.Args?["plus"]?.GetValue<int>() ?? 0;

        var rawFrames = dur * fps;
        var snapped = snapMultiple > 1
            ? (int)Math.Round(rawFrames / snapMultiple, MidpointRounding.AwayFromZero) * snapMultiple
            : (int)Math.Round(rawFrames, MidpointRounding.AwayFromZero);
        var total = Math.Max(1, snapped + plus);

        return new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
        {
            ["frames"] = JsonValue.Create(total)
        };
    }

    private static Dictionary<string, JsonNode?> EvalSize(DescriptorComputed comp, IReadOnlyDictionary<string, JsonNode?> resolved)
    {
        var aspectKey = comp.Inputs.GetValueOrDefault("aspect") ?? "aspect_ratio";
        var mpKey = comp.Inputs.GetValueOrDefault("megapixels") ?? "megapixels";

        var aspectStr = GetString(resolved, aspectKey);
        var mp = GetDouble(resolved, mpKey);
        var multipleOf = comp.Args?["multipleOf"]?.GetValue<int>() ?? 16;

        var parts = aspectStr.Split(':');
        if (parts.Length != 2 ||
            !double.TryParse(parts[0], CultureInfo.InvariantCulture, out var aw) ||
            !double.TryParse(parts[1], CultureInfo.InvariantCulture, out var ah) ||
            aw <= 0 || ah <= 0)
        {
            throw new TemplateBindException($"Invalid aspect ratio '{aspectStr}'.");
        }

        var pixels = mp * 1_000_000.0;
        var ratio = aw / ah;
        var rawW = Math.Sqrt(pixels * ratio);
        var rawH = rawW / ratio;

        var w = Math.Max(multipleOf, (int)Math.Round(rawW / multipleOf, MidpointRounding.AwayFromZero) * multipleOf);
        var h = Math.Max(multipleOf, (int)Math.Round(rawH / multipleOf, MidpointRounding.AwayFromZero) * multipleOf);

        return new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
        {
            ["width"] = JsonValue.Create(w),
            ["height"] = JsonValue.Create(h)
        };
    }

    private static Dictionary<string, JsonNode?> EvalFormat(DescriptorComputed comp, IReadOnlyDictionary<string, JsonNode?> resolved)
    {
        var tpl = comp.Args?["template"]?.GetValue<string>() ?? "";
        var result = tpl;
        foreach (var (argName, paramName) in comp.Inputs)
        {
            var val = resolved.TryGetValue(paramName, out var node) && node is not null
                ? node.ToString()
                : "";
            result = result.Replace($"{{{argName}}}", val, StringComparison.Ordinal);
        }
        return new Dictionary<string, JsonNode?>(StringComparer.Ordinal)
        {
            [comp.Name] = JsonValue.Create(result)
        };
    }

    private static JsonNode? ApplyTransforms(JsonNode? node, List<DescriptorTransform>? transforms)
    {
        if (node is null || transforms is null || transforms.Count == 0)
            return node;

        JsonNode cur = node;
        foreach (var t in transforms)
        {
            cur = t.Op switch
            {
                "scale" => JsonValue.Create(AsDouble(cur) * (t.Args?["by"]?.GetValue<double>() ?? 1.0))!,
                "offset" => JsonValue.Create(AsDouble(cur) + (t.Args?["by"]?.GetValue<double>() ?? 0.0))!,
                "round" => JsonValue.Create((long)Math.Round(AsDouble(cur), MidpointRounding.AwayFromZero))!,
                "floor" => JsonValue.Create((long)Math.Floor(AsDouble(cur)))!,
                "ceil" => JsonValue.Create((long)Math.Ceiling(AsDouble(cur)))!,
                "clamp" => JsonValue.Create(Math.Clamp(
                    AsDouble(cur),
                    t.Args?["min"]?.GetValue<double>() ?? double.MinValue,
                    t.Args?["max"]?.GetValue<double>() ?? double.MaxValue))!,
                "snap" => ApplySnap(AsDouble(cur), t.Args),
                "map" => ApplyMap(cur, t.Args) ?? cur,
                "format" => JsonValue.Create((t.Args?["template"]?.GetValue<string>() ?? "{value}")
                    .Replace("{value}", cur.ToString(), StringComparison.Ordinal))!,
                "toString" => JsonValue.Create(cur.ToString())!,
                "toInt" => JsonValue.Create((long)Math.Round(AsDouble(cur), MidpointRounding.AwayFromZero))!,
                "toFloat" => JsonValue.Create(AsDouble(cur))!,
                "toBool" => JsonValue.Create(bool.Parse(cur.ToString()))!,
                _ => throw new TemplateBindException($"Unknown transform op '{t.Op}'.")
            };
        }
        return cur;
    }

    private static JsonNode ApplySnap(double v, JsonObject? args)
    {
        var mult = args?["multipleOf"]?.GetValue<double>() ?? 1.0;
        var plus = args?["plus"]?.GetValue<double>() ?? 0.0;
        var mode = args?["mode"]?.GetValue<string>() ?? "round";
        var q = v / mult;
        var snapped = mode switch
        {
            "floor" => Math.Floor(q) * mult,
            "ceil" => Math.Ceiling(q) * mult,
            _ => Math.Round(q, MidpointRounding.AwayFromZero) * mult
        };
        return JsonValue.Create((long)Math.Round(snapped + plus));
    }

    private static JsonNode? ApplyMap(JsonNode cur, JsonObject? args)
    {
        var table = args?["table"] as JsonObject;
        var key = cur.ToString();
        if (table is not null && table.TryGetPropertyValue(key, out var mapped))
            return mapped?.DeepClone();
        if (args is not null && args.TryGetPropertyValue("default", out var def))
            return def?.DeepClone();
        return cur;
    }

    private static double AsDouble(JsonNode node)
        => node is JsonValue jv && jv.TryGetValue<double>(out var d)
            ? d
            : double.Parse(node.ToString(), CultureInfo.InvariantCulture);

    private static double GetDouble(IReadOnlyDictionary<string, JsonNode?> resolved, string key)
    {
        if (!resolved.TryGetValue(key, out var node) || node is null)
            throw new TemplateBindException($"Missing input '{key}' for computed op.");
        return AsDouble(node);
    }

    private static string GetString(IReadOnlyDictionary<string, JsonNode?> resolved, string key)
    {
        if (!resolved.TryGetValue(key, out var node) || node is null)
            throw new TemplateBindException($"Missing input '{key}' for computed op.");
        return node is JsonValue jv && jv.TryGetValue<string>(out var s) ? s : node.ToString();
    }

    private static readonly HashSet<string> OutputPrefixKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "filename_prefix",
        "file_prefix",
        "output_prefix"
    };

    private static void ShortenOutputPrefixes(JsonObject workflow, List<BoundWrite> writes)
    {
        foreach (var (nodeId, nodeVal) in workflow)
        {
            if (nodeVal is not JsonObject nodeObj || nodeObj["inputs"] is not JsonObject inputs)
                continue;

            foreach (var (inputKey, inputVal) in inputs.ToList())
            {
                if (!OutputPrefixKeys.Contains(inputKey))
                    continue;
                if (inputVal is not JsonValue jv || !jv.TryGetValue<string>(out var rawPrefix) || string.IsNullOrEmpty(rawPrefix))
                    continue;

                var shortened = ShortenOutputPrefix(rawPrefix);
                if (string.Equals(shortened, rawPrefix, StringComparison.Ordinal))
                    continue;

                var oldClone = inputVal.DeepClone();
                var newNode = JsonValue.Create(shortened);
                inputs[inputKey] = newNode;
                writes.Add(new BoundWrite($"{nodeId}.{inputKey}", oldClone, newNode.DeepClone()));
            }
        }
    }

    /// <summary>
    /// Ensures ComfyUI output filename prefixes stay well under Linux's 255-byte NAME_MAX
    /// (preventing Errno 36 when a template binds a long prompt into filename_prefix).
    /// </summary>
    public static string ShortenOutputPrefix(string rawPrefix, int maxSegmentBytes = 100, int truncatedBodyBytes = 80)
    {
        var normalized = rawPrefix.Replace('\\', '/');
        var segments = normalized.Split('/');
        for (var i = 0; i < segments.Length; i++)
        {
            var seg = segments[i];
            if (string.IsNullOrEmpty(seg))
                continue;

            var cleaned = new string(seg.Where(c => !char.IsControl(c)).ToArray());
            if (Encoding.UTF8.GetByteCount(cleaned) <= maxSegmentBytes)
            {
                segments[i] = cleaned;
                continue;
            }

            var hash8 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(seg)))[..8];
            var sb = new StringBuilder();
            var bytes = 0;
            foreach (var rune in cleaned.EnumerateRunes())
            {
                var runeBytes = rune.Utf8SequenceLength;
                if (bytes + runeBytes > truncatedBodyBytes)
                    break;
                sb.Append(rune.ToString());
                bytes += runeBytes;
            }

            var stem = sb.ToString().TrimEnd(' ', '.', '_');
            segments[i] = string.IsNullOrEmpty(stem) ? hash8 : $"{stem}_{hash8}";
        }

        return string.Join('/', segments);
    }
}
