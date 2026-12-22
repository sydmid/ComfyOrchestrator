using System.Text.Json.Nodes;

namespace ComfyOrchestrator.Application.Features.Pipelines;

public static class PipelineStarterCatalog
{
    public static IReadOnlyList<PipelineStarterDto> GetStarters(string? scopeFilter = null)
    {
        var all = new List<PipelineStarterDto>
        {
            new(
                Key: "generic-video-revision",
                Name: "Library Video Revision & Upscale",
                Description: "Extract a reference frame from a Library video, regenerate via an I2V template, and save the revised asset to Library.",
                Scope: "Generic",
                Graph: new PipelineGraphDocument
                {
                    SchemaVersion = PipelineConstants.CurrentSchemaVersion,
                    Nodes =
                    [
                        new PipelineNodeDto
                        {
                            Id = "src_video",
                            Type = PipelineNodeTypes.SourceAsset,
                            Label = "Library Video",
                            Position = new PipelineNodePositionDto { X = 40, Y = 120 },
                            Params = new Dictionary<string, JsonNode?> { ["mediaType"] = "Video" }
                        },
                        new PipelineNodeDto
                        {
                            Id = "frame_grab",
                            Type = PipelineNodeTypes.MediaFrameCapture,
                            Label = "Frame Capture",
                            Position = new PipelineNodePositionDto { X = 300, Y = 120 },
                            Params = new Dictionary<string, JsonNode?> { ["at_ms"] = 1000 }
                        },
                        new PipelineNodeDto
                        {
                            Id = "gen_i2v",
                            Type = PipelineNodeTypes.TemplateRun,
                            Label = "I2V Template",
                            Position = new PipelineNodePositionDto { X = 560, Y = 120 },
                            Params = new Dictionary<string, JsonNode?> { ["prompt"] = "refined cinematic motion" }
                        },
                        new PipelineNodeDto
                        {
                            Id = "sink_lib",
                            Type = PipelineNodeTypes.SinkSaveAsset,
                            Label = "Save Revision to Library",
                            Position = new PipelineNodePositionDto { X = 860, Y = 120 }
                        }
                    ],
                    Edges =
                    [
                        new PipelineEdgeDto { Id = "e1", SourceNodeId = "src_video", SourcePort = "media", TargetNodeId = "frame_grab", TargetPort = "video" },
                        new PipelineEdgeDto { Id = "e2", SourceNodeId = "frame_grab", SourcePort = "image", TargetNodeId = "gen_i2v", TargetPort = "start_image" },
                        new PipelineEdgeDto { Id = "e3", SourceNodeId = "gen_i2v", SourcePort = "video", TargetNodeId = "sink_lib", TargetPort = "media" }
                    ]
                }),
            new(
                Key: "film-lookbook-to-take",
                Name: "Film Concept Still → I2V → Scene Take",
                Description: "Combine a Lookbook continuity anchor and Scene Board context to generate a concept still, animate to video, and write back as a Scene Take.",
                Scope: "Film",
                Graph: new PipelineGraphDocument
                {
                    SchemaVersion = PipelineConstants.CurrentSchemaVersion,
                    Nodes =
                    [
                        new PipelineNodeDto
                        {
                            Id = "ctx_lookbook",
                            Type = PipelineNodeTypes.ContextLookbook,
                            Label = "Lookbook Anchor",
                            Position = new PipelineNodePositionDto { X = 40, Y = 60 }
                        },
                        new PipelineNodeDto
                        {
                            Id = "ctx_scene",
                            Type = PipelineNodeTypes.ContextSceneBoard,
                            Label = "Scene Board Context",
                            Position = new PipelineNodePositionDto { X = 40, Y = 220 }
                        },
                        new PipelineNodeDto
                        {
                            Id = "gen_t2i",
                            Type = PipelineNodeTypes.TemplateRun,
                            Label = "T2I Concept Still",
                            Position = new PipelineNodePositionDto { X = 320, Y = 120 }
                        },
                        new PipelineNodeDto
                        {
                            Id = "gen_i2v",
                            Type = PipelineNodeTypes.TemplateRun,
                            Label = "I2V Shot",
                            Position = new PipelineNodePositionDto { X = 600, Y = 120 }
                        },
                        new PipelineNodeDto
                        {
                            Id = "sink_take",
                            Type = PipelineNodeTypes.SinkSceneTake,
                            Label = "Save Scene Take",
                            Position = new PipelineNodePositionDto { X = 880, Y = 120 }
                        }
                    ],
                    Edges =
                    [
                        new PipelineEdgeDto { Id = "e1", SourceNodeId = "ctx_scene", SourcePort = "text", TargetNodeId = "gen_t2i", TargetPort = "prompt" },
                        new PipelineEdgeDto { Id = "e2", SourceNodeId = "gen_t2i", SourcePort = "image", TargetNodeId = "gen_i2v", TargetPort = "start_image" },
                        new PipelineEdgeDto { Id = "e3", SourceNodeId = "gen_i2v", SourcePort = "video", TargetNodeId = "sink_take", TargetPort = "media" }
                    ]
                }),
            new(
                Key: "reel-kit-to-slot",
                Name: "Reel Material Kit → I2V → Slot",
                Description: "Pull showroom photography and Farsi hook context from a Material Kit, generate motion via I2V, and assign cleanly into a Reel Slot.",
                Scope: "Reels",
                Graph: new PipelineGraphDocument
                {
                    SchemaVersion = PipelineConstants.CurrentSchemaVersion,
                    Nodes =
                    [
                        new PipelineNodeDto
                        {
                            Id = "ctx_kit",
                            Type = PipelineNodeTypes.ContextMaterialKit,
                            Label = "Material Kit",
                            Position = new PipelineNodePositionDto { X = 40, Y = 120 }
                        },
                        new PipelineNodeDto
                        {
                            Id = "gen_i2v",
                            Type = PipelineNodeTypes.TemplateRun,
                            Label = "I2V Showroom Clip",
                            Position = new PipelineNodePositionDto { X = 340, Y = 120 }
                        },
                        new PipelineNodeDto
                        {
                            Id = "sink_slot",
                            Type = PipelineNodeTypes.SinkReelSlot,
                            Label = "Assign Reel Slot",
                            Position = new PipelineNodePositionDto { X = 640, Y = 120 }
                        }
                    ],
                    Edges =
                    [
                        new PipelineEdgeDto { Id = "e1", SourceNodeId = "ctx_kit", SourcePort = "image", TargetNodeId = "gen_i2v", TargetPort = "start_image" },
                        new PipelineEdgeDto { Id = "e2", SourceNodeId = "gen_i2v", SourcePort = "video", TargetNodeId = "sink_slot", TargetPort = "media" }
                    ]
                })
        };

        if (string.IsNullOrWhiteSpace(scopeFilter))
            return all;

        return all
            .Where(s => s.Scope.Equals(scopeFilter.Trim(), StringComparison.OrdinalIgnoreCase))
            .ToList();
    }
}
