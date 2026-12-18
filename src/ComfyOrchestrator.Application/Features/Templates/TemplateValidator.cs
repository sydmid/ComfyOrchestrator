using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;

namespace ComfyOrchestrator.Application.Features.Templates;

public sealed record TemplateValidationResult(
    bool IsValid,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings,
    WorkflowTemplateDescriptor? Descriptor,
    JsonObject? Workflow);

public static class TemplateValidator
{
    private static readonly JsonSchema CompiledSchema = JsonSchema.FromText(TemplateDescriptorSchema.V1);
    private const int MaxBytes = 5 * 1024 * 1024;

    public static TemplateValidationResult Validate(string workflowJsonText, string descriptorJsonText)
    {
        var errors = new List<string>();
        var warnings = new List<string>();

        // V9 size cap
        if (Encoding.UTF8.GetByteCount(workflowJsonText) > MaxBytes)
        {
            errors.Add("V9: Workflow JSON exceeds 5 MB limit.");
            return new TemplateValidationResult(false, errors, warnings, null, null);
        }

        // V1: API format
        JsonObject? workflow = null;
        try
        {
            workflow = JsonNode.Parse(workflowJsonText) as JsonObject;
        }
        catch (JsonException ex)
        {
            errors.Add($"V1: Invalid workflow JSON: {ex.Message}");
        }

        if (workflow is null)
        {
            errors.Add("V1: Workflow must be a JSON object.");
            return new TemplateValidationResult(false, errors, warnings, null, null);
        }

        if (workflow.ContainsKey("nodes") || workflow.ContainsKey("links"))
        {
            errors.Add("V1: UI workflow format detected ('nodes'/'links'). Export in ComfyUI API Format instead.");
            return new TemplateValidationResult(false, errors, warnings, null, null);
        }

        if (workflow.Count == 0)
        {
            errors.Add("V1: Workflow has no nodes.");
        }
        else
        {
            foreach (var (nodeId, nodeVal) in workflow)
            {
                if (nodeVal is not JsonObject nObj ||
                    nObj["class_type"] is not JsonValue ||
                    nObj["inputs"] is not JsonObject)
                {
                    errors.Add($"V1: Node '{nodeId}' must have 'class_type' and 'inputs'.");
                }
            }
        }

        // V2: Descriptor JSON Schema
        JsonDocument? descDoc = null;
        try
        {
            descDoc = JsonDocument.Parse(descriptorJsonText);
        }
        catch (JsonException ex)
        {
            errors.Add($"V2: Invalid descriptor JSON: {ex.Message}");
        }

        if (descDoc is null)
        {
            errors.Add("V2: Descriptor must be a JSON object.");
            return new TemplateValidationResult(false, errors, warnings, null, workflow);
        }

        using (descDoc)
        {
            var eval = CompiledSchema.Evaluate(descDoc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
            if (!eval.IsValid)
            {
                if (eval.Details is not null)
                {
                    foreach (var detail in eval.Details.Where(d => d.Errors is { Count: > 0 }))
                    {
                        foreach (var err in detail.Errors!)
                            errors.Add($"V2 ({detail.InstanceLocation}): {err.Key}: {err.Value}");
                    }
                }
                if (errors.Count == 0)
                    errors.Add("V2: Descriptor failed JSON Schema validation.");
                return new TemplateValidationResult(false, errors, warnings, null, workflow);
            }
        }

        var descriptor = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(descriptorJsonText, TemplateJsonOptions.Default);
        if (descriptor is null)
        {
            errors.Add("V2: Could not deserialize descriptor.");
            return new TemplateValidationResult(false, errors, warnings, null, workflow);
        }

        if (errors.Count > 0)
            return new TemplateValidationResult(false, errors, warnings, descriptor, workflow);

        // V3: Unique names
        var bindingNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var b in descriptor.Bindings)
        {
            if (!bindingNames.Add(b.Name))
                errors.Add($"V3: Duplicate binding name '{b.Name}'.");
        }
        if (descriptor.Computed is not null)
        {
            var compNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var c in descriptor.Computed)
            {
                if (!compNames.Add(c.Name))
                    errors.Add($"V3: Duplicate computed name '{c.Name}'.");
            }
        }
        var outNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var o in descriptor.Outputs)
        {
            if (!outNames.Add(o.Name))
                errors.Add($"V3: Duplicate output name '{o.Name}'.");
        }

        // V4 & V5 & V6: Target resolution & compatibility
        if (descriptor.Constants is not null)
        {
            foreach (var c in descriptor.Constants)
                ValidateTargetAddress(workflow, c.Ref, c.JsonPath, "constant", null, errors, warnings);
        }

        foreach (var b in descriptor.Bindings)
        {
            if (b.Type == "media")
            {
                if (b.Media is null || b.Media.Accepts.Count == 0)
                    errors.Add($"V6: Media binding '{b.Name}' must define media.accepts.");
                if (b.Targets.Count == 0)
                    errors.Add($"V6: Media binding '{b.Name}' must have at least one target.");
            }

            foreach (var t in b.Targets)
                ValidateTargetAddress(workflow, t.Ref, t.JsonPath, $"binding '{b.Name}'", b.Type, errors, warnings);
        }

        if (descriptor.Computed is not null)
        {
            foreach (var c in descriptor.Computed)
            {
                foreach (var t in c.Targets)
                    ValidateTargetAddress(workflow, t.Ref, t.JsonPath, $"computed '{c.Name}'", "int", errors, warnings);
            }
        }

        // V7: Kind sanity
        if (descriptor.Kind == "t2v" && !bindingNames.Contains("prompt"))
            errors.Add("V7: 't2v' template must include a 'prompt' binding.");
        if (descriptor.Kind == "i2v" && !bindingNames.Contains("start_image"))
            errors.Add("V7: 'i2v' template must include a 'start_image' binding.");
        if (descriptor.Kind == "r2v" && !descriptor.Bindings.Any(b => b.Type == "media"))
            errors.Add("V7: 'r2v' template must include at least one 'media' binding.");
        if (!descriptor.Bindings.Any(b => b.Type == "seed"))
            warnings.Add("V7: No 'seed' binding declared; runs will not be reproducible by seed.");

        // V8: Output selector matches >= 1 node
        foreach (var o in descriptor.Outputs)
        {
            if (!MatchesAnyNode(workflow, o.Node))
                errors.Add($"V8: Output '{o.Name}' selector did not match any node in the workflow.");
        }

        return new TemplateValidationResult(errors.Count == 0, errors, warnings, descriptor, workflow);
    }

    private static void ValidateTargetAddress(
        JsonObject workflow,
        string? refStr,
        string? jsonPathStr,
        string owner,
        string? bindingType,
        List<string> errors,
        List<string> warnings)
    {
        try
        {
            var (_, nodeObj, inputKey) = TemplateBinder.ResolveAddress(workflow, refStr, jsonPathStr);
            var existing = nodeObj["inputs"]![inputKey];
            if (bindingType is not null && existing is JsonValue jv)
            {
                var compatible = bindingType switch
                {
                    "int" or "seed" => jv.TryGetValue<long>(out _) || jv.TryGetValue<double>(out _),
                    "float" => jv.TryGetValue<double>(out _),
                    "bool" => jv.TryGetValue<bool>(out _),
                    "string" or "text" or "enum" or "media" => jv.TryGetValue<string>(out _),
                    _ => true
                };
                if (!compatible)
                    warnings.Add($"V5: {owner} ({bindingType}) targets '{refStr ?? jsonPathStr}' whose current literal is {existing.ToJsonString()}.");
            }
        }
        catch (TemplateBindException ex)
        {
            errors.Add($"V4 ({owner}): {ex.Message}");
        }
    }

    private static bool MatchesAnyNode(JsonObject workflow, DescriptorNodeSelector? sel)
    {
        if (sel is null) return workflow.Count > 0;
        if (string.IsNullOrEmpty(sel.Id) && string.IsNullOrEmpty(sel.ClassType) && string.IsNullOrEmpty(sel.Title))
            return false;

        foreach (var (nodeId, nodeVal) in workflow)
        {
            if (nodeVal is not JsonObject obj) continue;
            if (!string.IsNullOrEmpty(sel.Id) && nodeId != sel.Id) continue;
            if (!string.IsNullOrEmpty(sel.ClassType) && obj["class_type"]?.GetValue<string>() != sel.ClassType) continue;
            if (!string.IsNullOrEmpty(sel.Title) && obj["_meta"]?["title"]?.GetValue<string>() != sel.Title) continue;
            return true;
        }
        return false;
    }
}
