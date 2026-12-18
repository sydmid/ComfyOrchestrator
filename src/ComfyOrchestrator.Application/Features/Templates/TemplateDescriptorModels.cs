using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace ComfyOrchestrator.Application.Features.Templates;

public sealed class WorkflowTemplateDescriptor
{
    public int SchemaVersion { get; set; } = 1;
    public string Key { get; set; } = "";
    public string Kind { get; set; } = "t2v"; // t2v | i2v | r2v | other
    public string? DisplayName { get; set; }
    public string MediaRefFormat { get; set; } = "name"; // name | subfolder/name
    public List<DescriptorConstant>? Constants { get; set; }
    public List<DescriptorBinding> Bindings { get; set; } = [];
    public List<DescriptorComputed>? Computed { get; set; }
    public List<DescriptorOutput> Outputs { get; set; } = [];
    public DescriptorProgress? Progress { get; set; }
    public string DefaultsSource { get; set; } = "workflow"; // workflow | descriptor
}

public sealed class DescriptorConstant
{
    public string? Ref { get; set; }
    public string? JsonPath { get; set; }
    public JsonNode? Value { get; set; }
}

public sealed class DescriptorBinding
{
    public string Name { get; set; } = "";
    public string? Label { get; set; }
    public string Type { get; set; } = "string"; // string | text | int | float | bool | enum | seed | media
    public bool Required { get; set; }
    public JsonNode? Default { get; set; }
    public DescriptorConstraints? Constraints { get; set; }
    public DescriptorMediaSpec? Media { get; set; }
    public List<DescriptorTarget> Targets { get; set; } = [];
    public DescriptorUiHint? Ui { get; set; }
}

public sealed class DescriptorConstraints
{
    public double? Min { get; set; }
    public double? Max { get; set; }
    public double? Step { get; set; }
    public int? MaxLength { get; set; }
    public List<JsonNode>? Values { get; set; }
    public string? Pattern { get; set; }
}

public sealed class DescriptorMediaSpec
{
    public List<string> Accepts { get; set; } = [];
    public DescriptorCardinality? Cardinality { get; set; }
}

public sealed class DescriptorCardinality
{
    public int Min { get; set; }
    public int Max { get; set; } = 1;
}

public sealed class DescriptorTarget
{
    public string? Ref { get; set; }
    public string? JsonPath { get; set; }
    public string? From { get; set; }
    public int? Index { get; set; }
    public List<DescriptorTransform>? Transforms { get; set; }
}

public sealed class DescriptorTransform
{
    public string Op { get; set; } = "";
    public JsonObject? Args { get; set; }
}

public sealed class DescriptorComputed
{
    public string Name { get; set; } = "";
    public string Op { get; set; } = ""; // size | frames | format
    public Dictionary<string, string> Inputs { get; set; } = new(StringComparer.Ordinal);
    public JsonObject? Args { get; set; }
    public List<DescriptorTarget> Targets { get; set; } = [];
}

public sealed class DescriptorOutput
{
    public string Name { get; set; } = "";
    public string MediaType { get; set; } = "Video";
    public DescriptorNodeSelector? Node { get; set; }
    public List<string>? HistoryKeys { get; set; }
    public List<string>? Extensions { get; set; }
    public string Type { get; set; } = "output";
    public string Pick { get; set; } = "last";
    public bool Primary { get; set; } = true;
}

public sealed class DescriptorNodeSelector
{
    public string? Id { get; set; }
    public string? ClassType { get; set; }
    public string? Title { get; set; }
}

public sealed class DescriptorProgress
{
    public List<string>? PrimaryNodes { get; set; }
}

public sealed class DescriptorUiHint
{
    public string? Group { get; set; }
    public int? Order { get; set; }
    public bool? Multiline { get; set; }
    public string? Unit { get; set; }
}

public static class TemplateJsonOptions
{
    public static readonly JsonSerializerOptions Default = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
}

public static class TemplateDescriptorSchema
{
    public const string V1 = """
    {
      "$schema": "https://json-schema.org/draft/2020-12/schema",
      "$id": "https://comfyorchestrator.local/schemas/template-descriptor.v1.json",
      "title": "WorkflowTemplateDescriptor",
      "type": "object",
      "required": ["schemaVersion", "key", "kind", "bindings", "outputs"],
      "additionalProperties": false,
      "properties": {
        "schemaVersion": { "const": 1 },
        "key": { "type": "string", "pattern": "^[a-z0-9][a-z0-9-]{1,62}$" },
        "kind": { "enum": ["t2v", "i2v", "r2v", "other"] },
        "displayName": { "type": "string", "maxLength": 100 },
        "mediaRefFormat": { "enum": ["name", "subfolder/name"], "default": "name" },
        "constants": { "type": "array", "items": { "$ref": "#/$defs/constant" } },
        "bindings": { "type": "array", "minItems": 1, "items": { "$ref": "#/$defs/binding" } },
        "computed": { "type": "array", "items": { "$ref": "#/$defs/computed" } },
        "outputs": { "type": "array", "minItems": 1, "items": { "$ref": "#/$defs/output" } },
        "progress": {
          "type": "object", "additionalProperties": false,
          "properties": { "primaryNodes": { "type": "array", "items": { "type": "string" } } }
        },
        "defaultsSource": { "enum": ["workflow", "descriptor"], "default": "workflow" }
      },
      "$defs": {
        "address": {
          "type": "object",
          "oneOf": [ { "required": ["ref"] }, { "required": ["jsonPath"] } ],
          "properties": {
            "ref": { "type": "string", "pattern": "^[^.\\s]+\\.\\S+$" },
            "jsonPath": { "type": "string", "pattern": "^\\$" }
          }
        },
        "constant": {
          "allOf": [ { "$ref": "#/$defs/address" } ],
          "required": ["value"],
          "properties": { "value": {} }
        },
        "target": {
          "allOf": [ { "$ref": "#/$defs/address" } ],
          "properties": {
            "from": { "type": "string" },
            "index": { "type": "integer", "minimum": 0 },
            "transforms": { "type": "array", "items": { "$ref": "#/$defs/transform" } }
          }
        },
        "transform": {
          "type": "object", "required": ["op"],
          "properties": {
            "op": { "enum": ["scale", "offset", "round", "floor", "ceil", "clamp", "snap", "map", "format", "toString", "toInt", "toFloat", "toBool"] },
            "args": { "type": "object" }
          }
        },
        "binding": {
          "type": "object",
          "required": ["name", "type", "targets"],
          "additionalProperties": false,
          "properties": {
            "name": { "type": "string", "pattern": "^[a-z][a-z0-9_]{0,40}$" },
            "label": { "type": "string" },
            "type": { "enum": ["string", "text", "int", "float", "bool", "enum", "seed", "media"] },
            "required": { "type": "boolean", "default": false },
            "default": {},
            "constraints": {
              "type": "object", "additionalProperties": false,
              "properties": {
                "min": { "type": "number" }, "max": { "type": "number" }, "step": { "type": "number" },
                "maxLength": { "type": "integer" }, "values": { "type": "array" }, "pattern": { "type": "string" }
              }
            },
            "media": {
              "type": "object", "additionalProperties": false,
              "properties": {
                "accepts": { "type": "array", "items": { "enum": ["Image", "Video", "Audio"] }, "minItems": 1 },
                "cardinality": { "type": "object", "properties": { "min": { "type": "integer", "minimum": 0 }, "max": { "type": "integer", "minimum": 1 } } }
              },
              "required": ["accepts"]
            },
            "targets": { "type": "array", "items": { "$ref": "#/$defs/target" } },
            "ui": { "type": "object", "properties": { "group": {"type":"string"}, "order": {"type":"integer"}, "multiline": {"type":"boolean"}, "unit": {"type":"string"} } }
          }
        },
        "computed": {
          "type": "object", "required": ["name", "op", "inputs", "targets"],
          "properties": {
            "name": { "type": "string" },
            "op": { "enum": ["size", "frames", "format"] },
            "inputs": { "type": "object" },
            "args": { "type": "object" },
            "targets": { "type": "array", "minItems": 1, "items": { "$ref": "#/$defs/target" } }
          }
        },
        "output": {
          "type": "object", "required": ["name", "mediaType"],
          "properties": {
            "name": { "type": "string" },
            "mediaType": { "enum": ["Video", "Audio", "Image"] },
            "node": {
              "type": "object",
              "properties": { "id": { "type": "string" }, "classType": { "type": "string" }, "title": { "type": "string" } }
            },
            "historyKeys": { "type": "array", "items": { "type": "string" }, "default": ["videos", "images", "gifs", "audio"] },
            "extensions": { "type": "array", "items": { "type": "string" }, "default": [".mp4", ".webm", ".mov"] },
            "type": { "enum": ["output", "temp"], "default": "output" },
            "pick": { "enum": ["first", "last", "all"], "default": "last" },
            "primary": { "type": "boolean", "default": true }
          }
        }
      }
    }
    """;
}
