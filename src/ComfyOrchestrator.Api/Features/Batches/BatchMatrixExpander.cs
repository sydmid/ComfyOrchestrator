using System.Text.Json;
using System.Text.Json.Nodes;

namespace ComfyOrchestrator.Api.Features.Batches;

public sealed class BatchMatrixRequest
{
    public Guid TemplateId { get; set; }
    public Guid? ProjectId { get; set; }
    public string? Name { get; set; }
    public string Mode { get; set; } = "cartesian"; // cartesian | zip
    public Dictionary<string, JsonNode?> Base { get; set; } = new(StringComparer.Ordinal);
    public BatchAxes? Axes { get; set; }
    public int Repeat { get; set; } = 1;
    public string Order { get; set; } = "interleave-seeds"; // interleave-seeds | sequential
    public List<string>? PresetKeys { get; set; }
    public string? CameraMetaJson { get; set; }
}

public sealed class BatchAxes
{
    public List<string>? Prompt { get; set; }
    public BatchSeedAxis? Seed { get; set; }
    public Dictionary<string, List<Guid>>? Assets { get; set; }
}

public sealed class BatchSeedAxis
{
    public int? Random { get; set; }
    public List<long>? Fixed { get; set; }
}

public sealed record ExpandedJobSpec(
    Dictionary<string, JsonNode?> Params,
    Dictionary<string, List<Guid>> Assets,
    string? Label);

public static class BatchMatrixExpander
{
    public static List<ExpandedJobSpec> Expand(BatchMatrixRequest req, int maxBatchSize, Random? rng = null)
    {
        rng ??= Random.Shared;
        var prompts = req.Axes?.Prompt is { Count: > 0 } p ? p : [null!];
        var seeds = BuildSeeds(req.Axes?.Seed, req.Base, rng);

        // Asset combinations
        var assetCombinations = BuildAssetCombinations(req.Axes?.Assets);

        var repeat = Math.Max(1, req.Repeat);
        var specs = new List<ExpandedJobSpec>();

        if (req.Mode.Equals("zip", StringComparison.OrdinalIgnoreCase))
        {
            var count = Math.Max(prompts.Count, Math.Max(seeds.Count, assetCombinations.Count));
            for (var r = 0; r < repeat; r++)
            {
                for (var i = 0; i < count; i++)
                {
                    if (specs.Count >= maxBatchSize) return specs;
                    var prm = prompts[i % prompts.Count];
                    var seed = seeds[i % seeds.Count];
                    var assets = assetCombinations[i % assetCombinations.Count];
                    specs.Add(CreateSpec(req.Base, prm, seed, assets));
                }
            }
            return specs;
        }

        // Cartesian
        if (req.Order.Equals("interleave-seeds", StringComparison.OrdinalIgnoreCase))
        {
            for (var r = 0; r < repeat; r++)
            {
                foreach (var seed in seeds)
                {
                    foreach (var prm in prompts)
                    {
                        foreach (var assets in assetCombinations)
                        {
                            if (specs.Count >= maxBatchSize) return specs;
                            specs.Add(CreateSpec(req.Base, prm, seed, assets));
                        }
                    }
                }
            }
        }
        else
        {
            for (var r = 0; r < repeat; r++)
            {
                foreach (var prm in prompts)
                {
                    foreach (var assets in assetCombinations)
                    {
                        foreach (var seed in seeds)
                        {
                            if (specs.Count >= maxBatchSize) return specs;
                            specs.Add(CreateSpec(req.Base, prm, seed, assets));
                        }
                    }
                }
            }
        }

        return specs;
    }

    public static int ComputeTotalCount(BatchMatrixRequest req)
    {
        var pCount = req.Axes?.Prompt is { Count: > 0 } p ? p.Count : 1;
        var sCount = req.Axes?.Seed?.Fixed is { Count: > 0 } f
            ? f.Count
            : (req.Axes?.Seed?.Random is > 0 ? req.Axes.Seed.Random.Value : 1);

        var aCount = 1;
        if (req.Axes?.Assets is { Count: > 0 })
        {
            if (req.Mode.Equals("zip", StringComparison.OrdinalIgnoreCase))
            {
                var maxAsset = req.Axes.Assets.Values.Select(l => Math.Max(1, l.Count)).DefaultIfEmpty(1).Max();
                return Math.Max(pCount, Math.Max(sCount, maxAsset)) * Math.Max(1, req.Repeat);
            }
            foreach (var list in req.Axes.Assets.Values)
            {
                if (list.Count > 0) aCount *= list.Count;
            }
        }
        else if (req.Mode.Equals("zip", StringComparison.OrdinalIgnoreCase))
        {
            return Math.Max(pCount, sCount) * Math.Max(1, req.Repeat);
        }

        return pCount * sCount * aCount * Math.Max(1, req.Repeat);
    }

    private static List<long?> BuildSeeds(BatchSeedAxis? axis, Dictionary<string, JsonNode?> baseParams, Random rng)
    {
        if (axis?.Fixed is { Count: > 0 })
            return axis.Fixed.Select(s => (long?)s).ToList();

        if (axis?.Random is > 0)
        {
            var list = new List<long?>(axis.Random.Value);
            for (var i = 0; i < axis.Random.Value; i++)
                list.Add(rng.NextInt64(1, 9_007_199_254_740_991L));
            return list;
        }

        if (baseParams.TryGetValue("seed", out var seedNode) && seedNode is JsonValue jv)
        {
            if (jv.TryGetValue<long>(out var l)) return [l];
        }

        return [rng.NextInt64(1, 9_007_199_254_740_991L)];
    }

    private static List<Dictionary<string, List<Guid>>> BuildAssetCombinations(Dictionary<string, List<Guid>>? assetsAxis)
    {
        var result = new List<Dictionary<string, List<Guid>>> { new(StringComparer.Ordinal) };
        if (assetsAxis is null || assetsAxis.Count == 0)
            return result;

        foreach (var (role, ids) in assetsAxis)
        {
            if (ids.Count == 0) continue;
            var next = new List<Dictionary<string, List<Guid>>>();
            foreach (var existing in result)
            {
                foreach (var id in ids)
                {
                    var clone = existing.ToDictionary(kv => kv.Key, kv => new List<Guid>(kv.Value), StringComparer.Ordinal);
                    clone[role] = [id];
                    next.Add(clone);
                }
            }
            result = next;
        }
        return result;
    }

    private static ExpandedJobSpec CreateSpec(
        Dictionary<string, JsonNode?> baseParams,
        string? prompt,
        long? seed,
        Dictionary<string, List<Guid>> assets)
    {
        var p = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
        foreach (var (k, v) in baseParams)
            p[k] = v?.DeepClone();

        if (prompt is not null)
            p["prompt"] = JsonValue.Create(prompt);
        if (seed.HasValue)
            p["seed"] = JsonValue.Create(seed.Value);

        var label = prompt is not null
            ? (prompt.Length > 48 ? prompt[..48] + "…" : prompt)
            : null;
        return new ExpandedJobSpec(p, assets, label);
    }
}
