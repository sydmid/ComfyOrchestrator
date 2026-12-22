using System.Text.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Application.Features.Templates;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;

namespace ComfyOrchestrator.Application.Features.Pipelines;

public sealed record PipelinePortSpec(
    string Name,
    string Type,
    bool Required = false,
    IReadOnlyList<string>? Accepts = null,
    int MaxCardinality = 1,
    bool IsMulti = false);

public sealed record PipelineNodeTemplateInfo(
    Guid Id,
    string Key,
    int Version,
    bool IsActive,
    string WorkflowSha256,
    WorkflowTemplateDescriptor Descriptor,
    Guid? LatestActiveIdForKey = null,
    int? LatestActiveVersionForKey = null);

public sealed record PipelineValidationContext(
    IReadOnlyDictionary<Guid, PipelineNodeTemplateInfo> TemplatesById,
    IReadOnlyDictionary<Guid, MediaType> AssetMediaTypes,
    IReadOnlyDictionary<Guid, MediaType> ClipMediaTypes)
{
    public static PipelineValidationContext Empty { get; } = new(
        new Dictionary<Guid, PipelineNodeTemplateInfo>(),
        new Dictionary<Guid, MediaType>(),
        new Dictionary<Guid, MediaType>());
}

public static class PipelineDagValidator
{
    public static PipelineValidationResponse Validate(
        PipelineGraphDocument? graph,
        PipelineScope scope,
        PipelineValidationContext? context = null)
    {
        context ??= PipelineValidationContext.Empty;
        var errors = new List<PipelineDiagnosticDto>();
        var warnings = new List<PipelineDiagnosticDto>();

        if (graph is null)
        {
            errors.Add(new PipelineDiagnosticDto("SCHEMA_MISSING", "error", "Graph document is required."));
            return new PipelineValidationResponse(false, [], [], errors, warnings);
        }

        if (graph.SchemaVersion != PipelineConstants.CurrentSchemaVersion)
        {
            errors.Add(new PipelineDiagnosticDto(
                "SCHEMA_VERSION_UNSUPPORTED",
                "error",
                $"Unsupported graph schemaVersion '{graph.SchemaVersion}'. Expected {PipelineConstants.CurrentSchemaVersion}."));
            return new PipelineValidationResponse(false, [], [], errors, warnings);
        }

        var nodesById = new Dictionary<string, PipelineNodeDto>(StringComparer.Ordinal);
        foreach (var node in graph.Nodes)
        {
            if (string.IsNullOrWhiteSpace(node.Id))
            {
                errors.Add(new PipelineDiagnosticDto("NODE_ID_EMPTY", "error", "Every node must have a non-empty id."));
                continue;
            }
            if (!nodesById.TryAdd(node.Id, node))
            {
                errors.Add(new PipelineDiagnosticDto("NODE_ID_DUPLICATE", "error", $"Duplicate node id '{node.Id}'.", node.Id));
            }
            if (string.IsNullOrWhiteSpace(node.Type))
            {
                errors.Add(new PipelineDiagnosticDto("NODE_TYPE_EMPTY", "error", $"Node '{node.Id}' is missing type.", node.Id));
            }
        }

        var edgeIds = new HashSet<string>(StringComparer.Ordinal);
        var validEdges = new List<PipelineEdgeDto>();
        foreach (var edge in graph.Edges)
        {
            if (string.IsNullOrWhiteSpace(edge.Id))
            {
                errors.Add(new PipelineDiagnosticDto("EDGE_ID_EMPTY", "error", "Every edge must have a non-empty id."));
                continue;
            }
            if (!edgeIds.Add(edge.Id))
            {
                errors.Add(new PipelineDiagnosticDto("EDGE_ID_DUPLICATE", "error", $"Duplicate edge id '{edge.Id}'.", EdgeId: edge.Id));
                continue;
            }

            if (!nodesById.ContainsKey(edge.SourceNodeId))
            {
                errors.Add(new PipelineDiagnosticDto("EDGE_DANGLING_SOURCE", "error",
                    $"Edge '{edge.Id}' references missing source node '{edge.SourceNodeId}'.", edge.SourceNodeId, edge.Id));
                continue;
            }
            if (!nodesById.ContainsKey(edge.TargetNodeId))
            {
                errors.Add(new PipelineDiagnosticDto("EDGE_DANGLING_TARGET", "error",
                    $"Edge '{edge.Id}' references missing target node '{edge.TargetNodeId}'.", edge.TargetNodeId, edge.Id));
                continue;
            }
            if (string.Equals(edge.SourceNodeId, edge.TargetNodeId, StringComparison.Ordinal))
            {
                errors.Add(new PipelineDiagnosticDto("EDGE_SELF_LOOP", "error",
                    $"Edge '{edge.Id}' creates a self-loop on node '{edge.SourceNodeId}'.", edge.SourceNodeId, edge.Id));
                continue;
            }
            if (string.IsNullOrWhiteSpace(edge.SourcePort) || string.IsNullOrWhiteSpace(edge.TargetPort))
            {
                errors.Add(new PipelineDiagnosticDto("EDGE_PORT_EMPTY", "error",
                    $"Edge '{edge.Id}' must specify sourcePort and targetPort.", EdgeId: edge.Id));
                continue;
            }

            validEdges.Add(edge);
        }

        // Resolve ports & scope/template checks per node
        var inputsByNode = new Dictionary<string, IReadOnlyDictionary<string, PipelinePortSpec>>(StringComparer.Ordinal);
        var outputsByNode = new Dictionary<string, IReadOnlyDictionary<string, PipelinePortSpec>>(StringComparer.Ordinal);

        foreach (var node in nodesById.Values)
        {
            // Scope isolation
            if (scope == PipelineScope.Reels && PipelineNodeTypes.IsFilmOnly(node.Type))
            {
                errors.Add(new PipelineDiagnosticDto("SCOPE_VIOLATION", "error",
                    $"Film node '{node.Type}' is not allowed inside a Reels pipeline.", node.Id));
            }
            else if (scope == PipelineScope.Film && PipelineNodeTypes.IsReelsOnly(node.Type))
            {
                errors.Add(new PipelineDiagnosticDto("SCOPE_VIOLATION", "error",
                    $"Reels node '{node.Type}' is not allowed inside a Film pipeline.", node.Id));
            }
            else if (scope == PipelineScope.Generic && (PipelineNodeTypes.IsFilmOnly(node.Type) || PipelineNodeTypes.IsReelsOnly(node.Type)))
            {
                errors.Add(new PipelineDiagnosticDto("SCOPE_VIOLATION", "error",
                    $"Domain-specific node '{node.Type}' is not allowed inside a Generic pipeline.", node.Id));
            }

            // Bypass restrictions
            if (node.Bypass && (PipelineNodeTypes.IsSource(node.Type) || PipelineNodeTypes.IsSink(node.Type)))
            {
                errors.Add(new PipelineDiagnosticDto("BYPASS_NOT_ALLOWED", "error",
                    $"Node '{node.Id}' of type '{node.Type}' cannot be bypassed.", node.Id));
            }

            var (ins, outs) = ResolvePorts(node, context, errors, warnings);
            inputsByNode[node.Id] = ins.ToDictionary(p => p.Name, StringComparer.Ordinal);
            outputsByNode[node.Id] = outs.ToDictionary(p => p.Name, StringComparer.Ordinal);
        }

        // Edge port existence, type compatibility, cardinality
        var incomingByNodePort = new Dictionary<(string NodeId, string Port), List<PipelineEdgeDto>>();
        var incomingByNode = new Dictionary<string, List<PipelineEdgeDto>>(StringComparer.Ordinal);
        var outgoingByNode = new Dictionary<string, List<PipelineEdgeDto>>(StringComparer.Ordinal);

        foreach (var edge in validEdges)
        {
            if (!incomingByNode.TryGetValue(edge.TargetNodeId, out var inList))
                incomingByNode[edge.TargetNodeId] = inList = [];
            inList.Add(edge);

            if (!outgoingByNode.TryGetValue(edge.SourceNodeId, out var outList))
                outgoingByNode[edge.SourceNodeId] = outList = [];
            outList.Add(edge);

            var srcPorts = outputsByNode.GetValueOrDefault(edge.SourceNodeId);
            var tgtPorts = inputsByNode.GetValueOrDefault(edge.TargetNodeId);

            PipelinePortSpec? srcSpec = null;
            PipelinePortSpec? tgtSpec = null;

            if (srcPorts is not null && !srcPorts.TryGetValue(edge.SourcePort, out srcSpec))
            {
                errors.Add(new PipelineDiagnosticDto("PORT_NOT_FOUND", "error",
                    $"Source port '{edge.SourcePort}' does not exist on node '{edge.SourceNodeId}'.",
                    edge.SourceNodeId, edge.Id, edge.SourcePort));
            }

            if (tgtPorts is not null && !tgtPorts.TryGetValue(edge.TargetPort, out tgtSpec))
            {
                errors.Add(new PipelineDiagnosticDto("PORT_NOT_FOUND", "error",
                    $"Target port '{edge.TargetPort}' does not exist on node '{edge.TargetNodeId}'.",
                    edge.TargetNodeId, edge.Id, edge.TargetPort));
            }

            if (srcSpec is not null && tgtSpec is not null)
            {
                if (!PipelinePortTypes.AreCompatible(srcSpec.Type, srcSpec.Accepts, tgtSpec.Type, tgtSpec.Accepts))
                {
                    errors.Add(new PipelineDiagnosticDto("PORT_TYPE_MISMATCH", "error",
                        $"Cannot connect '{edge.SourceNodeId}.{edge.SourcePort}' ({srcSpec.Type}) to '{edge.TargetNodeId}.{edge.TargetPort}' ({tgtSpec.Type}).",
                        edge.TargetNodeId, edge.Id, edge.TargetPort));
                }
            }

            var key = (edge.TargetNodeId, edge.TargetPort);
            if (!incomingByNodePort.TryGetValue(key, out var list))
                incomingByNodePort[key] = list = [];
            list.Add(edge);
        }

        // Cardinality & required input checks
        foreach (var node in nodesById.Values)
        {
            var ins = inputsByNode[node.Id];
            foreach (var port in ins.Values)
            {
                var wired = incomingByNodePort.GetValueOrDefault((node.Id, port.Name));
                var count = wired?.Count ?? 0;

                if (count > port.MaxCardinality)
                {
                    errors.Add(new PipelineDiagnosticDto("PORT_CARDINALITY_EXCEEDED", "error",
                        $"Input port '{node.Id}.{port.Name}' accepts at most {port.MaxCardinality} connection(s), found {count}.",
                        node.Id, PortName: port.Name));
                }

                if (port.Required && !node.Bypass && count == 0 && !HasInlineParamValue(node, port.Name))
                {
                    errors.Add(new PipelineDiagnosticDto("REQUIRED_INPUT_MISSING", "error",
                        $"Required input '{port.Name}' on node '{node.Id}' is neither connected nor set.",
                        node.Id, PortName: port.Name));
                }
            }
        }

        // Bypass pass-through compatibility checks
        foreach (var node in nodesById.Values.Where(n => n.Bypass && !PipelineNodeTypes.IsSource(n.Type) && !PipelineNodeTypes.IsSink(n.Type)))
        {
            var outs = outgoingByNode.GetValueOrDefault(node.Id);
            if (outs is null || outs.Count == 0) continue;

            var passThroughSource = FindEffectivePassThroughPort(node.Id, nodesById, incomingByNode, outputsByNode, []);
            if (passThroughSource is null)
            {
                errors.Add(new PipelineDiagnosticDto("BYPASS_NO_UPSTREAM", "error",
                    $"Bypassed node '{node.Id}' has downstream consumers but no compatible upstream input edge to pass through.",
                    node.Id));
                continue;
            }

            foreach (var outEdge in outs)
            {
                var tgtPorts = inputsByNode.GetValueOrDefault(outEdge.TargetNodeId);
                if (tgtPorts is not null && tgtPorts.TryGetValue(outEdge.TargetPort, out var tgtSpec))
                {
                    if (!PipelinePortTypes.AreCompatible(passThroughSource.Type, passThroughSource.Accepts, tgtSpec.Type, tgtSpec.Accepts))
                    {
                        errors.Add(new PipelineDiagnosticDto("BYPASS_TYPE_MISMATCH", "error",
                            $"Bypassed node '{node.Id}' passes through {passThroughSource.Type}, incompatible with '{outEdge.TargetNodeId}.{outEdge.TargetPort}' ({tgtSpec.Type}).",
                            node.Id, outEdge.Id, outEdge.TargetPort));
                    }
                }
            }
        }

        // Kahn's topological sort for cycle detection
        var inDegree = nodesById.Keys.ToDictionary(id => id, _ => 0, StringComparer.Ordinal);
        var adjacency = nodesById.Keys.ToDictionary(id => id, _ => new List<string>(), StringComparer.Ordinal);

        foreach (var edge in validEdges)
        {
            adjacency[edge.SourceNodeId].Add(edge.TargetNodeId);
            inDegree[edge.TargetNodeId]++;
        }

        var queue = new Queue<string>(inDegree.Where(kv => kv.Value == 0).Select(kv => kv.Key).OrderBy(x => x, StringComparer.Ordinal));
        var topo = new List<string>(nodesById.Count);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            topo.Add(current);

            foreach (var next in adjacency[current].OrderBy(x => x, StringComparer.Ordinal))
            {
                inDegree[next]--;
                if (inDegree[next] == 0)
                    queue.Enqueue(next);
            }
        }

        var cyclic = Array.Empty<string>();
        if (topo.Count < nodesById.Count)
        {
            cyclic = inDegree.Where(kv => kv.Value > 0).Select(kv => kv.Key).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            errors.Add(new PipelineDiagnosticDto(
                "GRAPH_CYCLE_DETECTED",
                "error",
                $"Cycle detected involving node(s): {string.Join(", ", cyclic)}."));
        }

        return new PipelineValidationResponse(
            IsValid: errors.Count == 0,
            TopologicalOrder: topo,
            CyclicNodeIds: cyclic,
            Errors: errors,
            Warnings: warnings);
    }

    private static PipelinePortSpec? FindEffectivePassThroughPort(
        string nodeId,
        Dictionary<string, PipelineNodeDto> nodesById,
        Dictionary<string, List<PipelineEdgeDto>> incomingByNode,
        Dictionary<string, IReadOnlyDictionary<string, PipelinePortSpec>> outputsByNode,
        HashSet<string> visited)
    {
        if (!visited.Add(nodeId)) return null;

        var ins = incomingByNode.GetValueOrDefault(nodeId);
        if (ins is null || ins.Count == 0) return null;

        // Prefer first incoming media edge, else first incoming edge
        PipelinePortSpec? fallback = null;
        foreach (var e in ins)
        {
            if (!nodesById.TryGetValue(e.SourceNodeId, out var srcNode)) continue;
            PipelinePortSpec? port = null;
            if (srcNode.Bypass && !PipelineNodeTypes.IsSource(srcNode.Type) && !PipelineNodeTypes.IsSink(srcNode.Type))
            {
                port = FindEffectivePassThroughPort(srcNode.Id, nodesById, incomingByNode, outputsByNode, visited);
            }
            else
            {
                outputsByNode.GetValueOrDefault(e.SourceNodeId)?.TryGetValue(e.SourcePort, out port);
            }

            if (port is null) continue;
            if (PipelinePortTypes.IsMediaType(port.Type)) return port;
            fallback ??= port;
        }
        return fallback;
    }

    private static bool HasInlineParamValue(PipelineNodeDto node, string portName)
    {
        if (!node.Params.TryGetValue(portName, out var val) || val is null)
            return false;
        if (val is JsonValue jv && jv.TryGetValue<string>(out var s))
            return !string.IsNullOrWhiteSpace(s);
        return true;
    }

    public static (IReadOnlyList<PipelinePortSpec> Inputs, IReadOnlyList<PipelinePortSpec> Outputs) ResolvePorts(
        PipelineNodeDto node,
        PipelineValidationContext context,
        List<PipelineDiagnosticDto> errors,
        List<PipelineDiagnosticDto> warnings)
    {
        switch (node.Type)
        {
            case PipelineNodeTypes.SourceAsset:
            {
                var mediaType = PipelinePortTypes.Media;
                if (TryGetGuidParam(node.Params, "assetId", out var assetId) &&
                    context.AssetMediaTypes.TryGetValue(assetId, out var mt))
                {
                    mediaType = mt.ToString();
                }
                else if (TryGetStringParam(node.Params, "mediaType", out var declared) && !string.IsNullOrWhiteSpace(declared))
                {
                    mediaType = PipelinePortTypes.NormalizeDescriptorType(declared);
                }
                return ([], [new PipelinePortSpec("media", mediaType)]);
            }
            case PipelineNodeTypes.SourceClip:
            {
                var mediaType = PipelinePortTypes.Media;
                if (TryGetGuidParam(node.Params, "clipId", out var clipId) &&
                    context.ClipMediaTypes.TryGetValue(clipId, out var mt))
                {
                    mediaType = mt.ToString();
                }
                else if (TryGetStringParam(node.Params, "mediaType", out var declared) && !string.IsNullOrWhiteSpace(declared))
                {
                    mediaType = PipelinePortTypes.NormalizeDescriptorType(declared);
                }
                return ([], [new PipelinePortSpec("media", mediaType)]);
            }
            case PipelineNodeTypes.SourcePrompt:
                return ([], [new PipelinePortSpec("text", PipelinePortTypes.Text)]);

            case PipelineNodeTypes.SourceParam:
            {
                var pt = TryGetStringParam(node.Params, "paramType", out var declared)
                    ? PipelinePortTypes.NormalizeDescriptorType(declared)
                    : PipelinePortTypes.String;
                return ([], [new PipelinePortSpec("value", pt)]);
            }

            case PipelineNodeTypes.MediaFrameCapture:
                return (
                    [
                        new PipelinePortSpec("video", PipelinePortTypes.Video, Required: true),
                        new PipelinePortSpec("at_ms", PipelinePortTypes.Int, Required: false)
                    ],
                    [new PipelinePortSpec("image", PipelinePortTypes.Image)]);

            case PipelineNodeTypes.MediaTrim:
                return (
                    [
                        new PipelinePortSpec("video", PipelinePortTypes.Video, Required: true),
                        new PipelinePortSpec("start_ms", PipelinePortTypes.Int, Required: false),
                        new PipelinePortSpec("end_ms", PipelinePortTypes.Int, Required: false)
                    ],
                    [new PipelinePortSpec("video", PipelinePortTypes.Video)]);

            case PipelineNodeTypes.MediaAssemble:
                return (
                    [new PipelinePortSpec("clips", PipelinePortTypes.Media, Required: true, Accepts: [PipelinePortTypes.Video, PipelinePortTypes.Image], MaxCardinality: 32, IsMulti: true)],
                    [new PipelinePortSpec("video", PipelinePortTypes.Video)]);

            case PipelineNodeTypes.ContextLookbook:
                return ([], [
                    new PipelinePortSpec("image", PipelinePortTypes.Image),
                    new PipelinePortSpec("text", PipelinePortTypes.Text)
                ]);

            case PipelineNodeTypes.ContextSceneBoard:
                return ([], [
                    new PipelinePortSpec("text", PipelinePortTypes.Text),
                    new PipelinePortSpec("shot_code", PipelinePortTypes.String)
                ]);

            case PipelineNodeTypes.ContextMaterialKit:
                return ([], [
                    new PipelinePortSpec("image", PipelinePortTypes.Image),
                    new PipelinePortSpec("text", PipelinePortTypes.Text)
                ]);

            case PipelineNodeTypes.SinkSaveAsset:
                return (
                    [new PipelinePortSpec("media", PipelinePortTypes.Media, Required: true, Accepts: [PipelinePortTypes.Image, PipelinePortTypes.Video, PipelinePortTypes.Audio])],
                    []);

            case PipelineNodeTypes.SinkSceneTake:
            case PipelineNodeTypes.SinkSequenceClip:
            case PipelineNodeTypes.SinkReelSlot:
                return (
                    [new PipelinePortSpec("media", PipelinePortTypes.Media, Required: true, Accepts: [PipelinePortTypes.Video, PipelinePortTypes.Image])],
                    []);

            case PipelineNodeTypes.TemplateRun:
                return ResolveTemplatePorts(node, context, errors, warnings);

            default:
                errors.Add(new PipelineDiagnosticDto("NODE_TYPE_UNKNOWN", "error",
                    $"Unknown node type '{node.Type}' on node '{node.Id}'.", node.Id));
                return ([], []);
        }
    }

    private static (IReadOnlyList<PipelinePortSpec> Inputs, IReadOnlyList<PipelinePortSpec> Outputs) ResolveTemplatePorts(
        PipelineNodeDto node,
        PipelineValidationContext context,
        List<PipelineDiagnosticDto> errors,
        List<PipelineDiagnosticDto> warnings)
    {
        if (string.Equals(node.TemplateKey, TemplateService.ExternalImportTemplateKey, StringComparison.Ordinal))
        {
            errors.Add(new PipelineDiagnosticDto("EXTERNAL_IMPORT_FORBIDDEN", "error",
                $"System template '{TemplateService.ExternalImportTemplateKey}' cannot be used in pipeline graphs.", node.Id));
            return ([], []);
        }

        if (!node.TemplateId.HasValue)
        {
            errors.Add(new PipelineDiagnosticDto("TEMPLATE_ID_MISSING", "error",
                $"Template node '{node.Id}' must specify templateId.", node.Id));
            return ([], []);
        }

        if (!context.TemplatesById.TryGetValue(node.TemplateId.Value, out var tpl))
        {
            errors.Add(new PipelineDiagnosticDto("TEMPLATE_NOT_FOUND", "error",
                $"Template '{node.TemplateId.Value}' referenced by node '{node.Id}' was not found.", node.Id));
            return ([], []);
        }

        if (string.Equals(tpl.Key, TemplateService.ExternalImportTemplateKey, StringComparison.Ordinal))
        {
            errors.Add(new PipelineDiagnosticDto("EXTERNAL_IMPORT_FORBIDDEN", "error",
                $"System template '{TemplateService.ExternalImportTemplateKey}' cannot be used in pipeline graphs.", node.Id));
            return ([], []);
        }

        if (!tpl.IsActive && tpl.LatestActiveIdForKey.HasValue && tpl.LatestActiveIdForKey.Value != tpl.Id)
        {
            warnings.Add(new PipelineDiagnosticDto(
                "TEMPLATE_VERSION_DRIFT",
                "warning",
                $"Node '{node.Id}' pins inactive template '{tpl.Key}' v{tpl.Version}; newer active version v{tpl.LatestActiveVersionForKey} is available.",
                node.Id,
                SuggestedTemplateId: tpl.LatestActiveIdForKey));
        }
        else if (!tpl.IsActive)
        {
            warnings.Add(new PipelineDiagnosticDto(
                "TEMPLATE_INACTIVE",
                "warning",
                $"Template '{tpl.Key}' v{tpl.Version} on node '{node.Id}' is inactive.",
                node.Id));
        }

        if (!string.IsNullOrWhiteSpace(node.TemplateSha256) &&
            !string.Equals(node.TemplateSha256, tpl.WorkflowSha256, StringComparison.OrdinalIgnoreCase))
        {
            warnings.Add(new PipelineDiagnosticDto(
                "TEMPLATE_SHA_MISMATCH",
                "warning",
                $"Template '{tpl.Key}' checksum changed since node '{node.Id}' was saved.",
                node.Id));
        }

        var inputs = new List<PipelinePortSpec>();
        foreach (var b in tpl.Descriptor.Bindings)
        {
            var isMedia = string.Equals(b.Type, "media", StringComparison.OrdinalIgnoreCase);
            var portType = isMedia ? PipelinePortTypes.Media : PipelinePortTypes.NormalizeDescriptorType(b.Type);
            var accepts = isMedia && b.Media?.Accepts is { Count: > 0 } ? b.Media.Accepts : null;
            var maxCard = isMedia ? (b.Media?.Cardinality?.Max ?? 1) : 1;
            var required = b.Required && b.Default is null && b.Type != "seed";

            inputs.Add(new PipelinePortSpec(
                Name: b.Name,
                Type: portType,
                Required: required,
                Accepts: accepts,
                MaxCardinality: Math.Max(1, maxCard),
                IsMulti: maxCard > 1));
        }

        var outputs = tpl.Descriptor.Outputs
            .Select(o => new PipelinePortSpec(o.Name, PipelinePortTypes.NormalizeDescriptorType(o.MediaType)))
            .ToList();

        return (inputs, outputs);
    }

    public static bool TryGetGuidParam(IReadOnlyDictionary<string, JsonNode?> parameters, string key, out Guid value)
    {
        value = Guid.Empty;
        if (!parameters.TryGetValue(key, out var node) || node is null) return false;
        if (node is JsonValue jv && jv.TryGetValue<string>(out var s) && Guid.TryParse(s, out value))
            return true;
        return false;
    }

    public static bool TryGetStringParam(IReadOnlyDictionary<string, JsonNode?> parameters, string key, out string value)
    {
        value = "";
        if (!parameters.TryGetValue(key, out var node) || node is null) return false;
        if (node is JsonValue jv && jv.TryGetValue<string>(out var s))
        {
            value = s;
            return true;
        }
        return false;
    }

    public static bool TryGetIntParam(IReadOnlyDictionary<string, JsonNode?> parameters, string key, out int value)
    {
        value = 0;
        if (!parameters.TryGetValue(key, out var node) || node is null) return false;
        if (node is JsonValue jv)
        {
            if (jv.TryGetValue<int>(out value)) return true;
            if (jv.TryGetValue<long>(out var l)) { value = (int)l; return true; }
            if (jv.TryGetValue<double>(out var d)) { value = (int)Math.Round(d); return true; }
            if (jv.TryGetValue<string>(out var s) && int.TryParse(s, out value)) return true;
        }
        return false;
    }

    public static PipelineGraphDocument? DeserializeGraph(string json, out string? error)
    {
        error = null;
        try
        {
            var doc = JsonSerializer.Deserialize<PipelineGraphDocument>(json, PipelineJsonOptions.Default);
            if (doc is null)
            {
                error = "Graph JSON deserialized to null.";
                return null;
            }
            return doc;
        }
        catch (JsonException ex)
        {
            error = $"Invalid Graph JSON: {ex.Message}";
            return null;
        }
    }
}
