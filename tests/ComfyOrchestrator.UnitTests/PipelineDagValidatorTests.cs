using System.Text.Json.Nodes;
using ComfyOrchestrator.Application.Features.Pipelines;
using ComfyOrchestrator.Application.Features.Templates;
using ComfyOrchestrator.Domain.Enums;
using Shouldly;
using Xunit;

namespace ComfyOrchestrator.UnitTests;

[Trait("Category", "Unit")]
public sealed class PipelineDagValidatorTests
{
    private static PipelineNodeTemplateInfo MakeTemplate(
        Guid id,
        string key,
        int version = 1,
        bool isActive = true,
        string sha = "abc123",
        Guid? latestActiveId = null,
        int? latestActiveVersion = null,
        List<DescriptorBinding>? bindings = null,
        List<DescriptorOutput>? outputs = null)
    {
        var desc = new WorkflowTemplateDescriptor
        {
            Key = key,
            Kind = "i2v",
            Bindings = bindings ??
            [
                new DescriptorBinding { Name = "prompt", Type = "text", Required = true },
                new DescriptorBinding
                {
                    Name = "start_image",
                    Type = "media",
                    Required = true,
                    Media = new DescriptorMediaSpec { Accepts = ["Image"], Cardinality = new DescriptorCardinality { Min = 1, Max = 1 } }
                },
                new DescriptorBinding { Name = "steps", Type = "int", Default = 8 },
                new DescriptorBinding { Name = "cfg", Type = "float", Default = 1.0 },
                new DescriptorBinding { Name = "seed", Type = "seed" }
            ],
            Outputs = outputs ??
            [
                new DescriptorOutput { Name = "video", MediaType = "Video" }
            ]
        };

        return new PipelineNodeTemplateInfo(id, key, version, isActive, sha, desc, latestActiveId, latestActiveVersion);
    }

    [Fact]
    public void Rejects_Unsupported_SchemaVersion()
    {
        var doc = new PipelineGraphDocument { SchemaVersion = 99 };
        var res = PipelineDagValidator.Validate(doc, PipelineScope.Generic);

        res.IsValid.ShouldBeFalse();
        res.Errors.ShouldContain(e => e.Code == "SCHEMA_VERSION_UNSUPPORTED");
    }

    [Fact]
    public void Detects_Cycles_And_Returns_Exact_Cyclic_NodeIds()
    {
        var doc = new PipelineGraphDocument
        {
            Nodes =
            [
                new PipelineNodeDto { Id = "a", Type = PipelineNodeTypes.MediaTrim },
                new PipelineNodeDto { Id = "b", Type = PipelineNodeTypes.MediaTrim },
                new PipelineNodeDto { Id = "c", Type = PipelineNodeTypes.SinkSaveAsset }
            ],
            Edges =
            [
                new PipelineEdgeDto { Id = "e1", SourceNodeId = "a", SourcePort = "video", TargetNodeId = "b", TargetPort = "video" },
                new PipelineEdgeDto { Id = "e2", SourceNodeId = "b", SourcePort = "video", TargetNodeId = "a", TargetPort = "video" },
                new PipelineEdgeDto { Id = "e3", SourceNodeId = "b", SourcePort = "video", TargetNodeId = "c", TargetPort = "media" }
            ]
        };

        var res = PipelineDagValidator.Validate(doc, PipelineScope.Generic);
        res.IsValid.ShouldBeFalse();
        res.Errors.ShouldContain(e => e.Code == "GRAPH_CYCLE_DETECTED");
        res.CyclicNodeIds.ShouldContain("a");
        res.CyclicNodeIds.ShouldContain("b");
    }

    [Fact]
    public void Enforces_Port_Type_Mismatch_And_Numeric_Widening()
    {
        var tplId = Guid.NewGuid();
        var tpl = MakeTemplate(tplId, "test-i2v");
        var ctx = new PipelineValidationContext(
            new Dictionary<Guid, PipelineNodeTemplateInfo> { [tplId] = tpl },
            new Dictionary<Guid, MediaType>(),
            new Dictionary<Guid, MediaType>());

        // Valid: Int -> Float widening + Seed -> Int widening + Image -> start_image
        var validDoc = new PipelineGraphDocument
        {
            Nodes =
            [
                new PipelineNodeDto { Id = "img", Type = PipelineNodeTypes.SourceAsset, Params = new() { ["mediaType"] = "Image" } },
                new PipelineNodeDto { Id = "prompt", Type = PipelineNodeTypes.SourcePrompt, Params = new() { ["text"] = "hello" } },
                new PipelineNodeDto { Id = "intParam", Type = PipelineNodeTypes.SourceParam, Params = new() { ["paramType"] = "int", ["value"] = 2 } },
                new PipelineNodeDto { Id = "seedParam", Type = PipelineNodeTypes.SourceParam, Params = new() { ["paramType"] = "seed", ["value"] = 42 } },
                new PipelineNodeDto { Id = "tpl", Type = PipelineNodeTypes.TemplateRun, TemplateId = tplId }
            ],
            Edges =
            [
                new PipelineEdgeDto { Id = "e1", SourceNodeId = "img", SourcePort = "media", TargetNodeId = "tpl", TargetPort = "start_image" },
                new PipelineEdgeDto { Id = "e2", SourceNodeId = "prompt", SourcePort = "text", TargetNodeId = "tpl", TargetPort = "prompt" },
                new PipelineEdgeDto { Id = "e3", SourceNodeId = "intParam", SourcePort = "value", TargetNodeId = "tpl", TargetPort = "cfg" },
                new PipelineEdgeDto { Id = "e4", SourceNodeId = "seedParam", SourcePort = "value", TargetNodeId = "tpl", TargetPort = "steps" }
            ]
        };
        PipelineDagValidator.Validate(validDoc, PipelineScope.Generic, ctx).IsValid.ShouldBeTrue();

        // Invalid: Audio -> start_image (accepts Image only)
        var badDoc = new PipelineGraphDocument
        {
            Nodes =
            [
                new PipelineNodeDto { Id = "aud", Type = PipelineNodeTypes.SourceAsset, Params = new() { ["mediaType"] = "Audio" } },
                new PipelineNodeDto { Id = "tpl", Type = PipelineNodeTypes.TemplateRun, TemplateId = tplId, Params = new() { ["prompt"] = "hi" } }
            ],
            Edges =
            [
                new PipelineEdgeDto { Id = "e1", SourceNodeId = "aud", SourcePort = "media", TargetNodeId = "tpl", TargetPort = "start_image" }
            ]
        };
        var badRes = PipelineDagValidator.Validate(badDoc, PipelineScope.Generic, ctx);
        badRes.IsValid.ShouldBeFalse();
        badRes.Errors.ShouldContain(e => e.Code == "PORT_TYPE_MISMATCH");
    }

    [Fact]
    public void Enforces_Media_Cardinality_Max()
    {
        var tplId = Guid.NewGuid();
        var tpl = MakeTemplate(tplId, "test-i2v");
        var ctx = new PipelineValidationContext(
            new Dictionary<Guid, PipelineNodeTemplateInfo> { [tplId] = tpl },
            new Dictionary<Guid, MediaType>(),
            new Dictionary<Guid, MediaType>());

        var doc = new PipelineGraphDocument
        {
            Nodes =
            [
                new PipelineNodeDto { Id = "i1", Type = PipelineNodeTypes.SourceAsset, Params = new() { ["mediaType"] = "Image" } },
                new PipelineNodeDto { Id = "i2", Type = PipelineNodeTypes.SourceAsset, Params = new() { ["mediaType"] = "Image" } },
                new PipelineNodeDto { Id = "tpl", Type = PipelineNodeTypes.TemplateRun, TemplateId = tplId, Params = new() { ["prompt"] = "hi" } }
            ],
            Edges =
            [
                new PipelineEdgeDto { Id = "e1", SourceNodeId = "i1", SourcePort = "media", TargetNodeId = "tpl", TargetPort = "start_image" },
                new PipelineEdgeDto { Id = "e2", SourceNodeId = "i2", SourcePort = "media", TargetNodeId = "tpl", TargetPort = "start_image" }
            ]
        };

        var res = PipelineDagValidator.Validate(doc, PipelineScope.Generic, ctx);
        res.IsValid.ShouldBeFalse();
        res.Errors.ShouldContain(e => e.Code == "PORT_CARDINALITY_EXCEEDED");
    }

    [Fact]
    public void Enforces_Bypass_Rules()
    {
        // Cannot bypass source or sink
        var srcBypass = new PipelineGraphDocument
        {
            Nodes =
            [
                new PipelineNodeDto { Id = "s", Type = PipelineNodeTypes.SourceAsset, Bypass = true, Params = new() { ["mediaType"] = "Video" } },
                new PipelineNodeDto { Id = "o", Type = PipelineNodeTypes.SinkSaveAsset, Bypass = true }
            ],
            Edges = [new PipelineEdgeDto { Id = "e1", SourceNodeId = "s", SourcePort = "media", TargetNodeId = "o", TargetPort = "media" }]
        };
        var r1 = PipelineDagValidator.Validate(srcBypass, PipelineScope.Generic);
        r1.IsValid.ShouldBeFalse();
        r1.Errors.Count(e => e.Code == "BYPASS_NOT_ALLOWED").ShouldBe(2);

        // Compatible bypass pass-through (Video -> bypassed Trim -> SaveAsset)
        var okBypass = new PipelineGraphDocument
        {
            Nodes =
            [
                new PipelineNodeDto { Id = "s", Type = PipelineNodeTypes.SourceAsset, Params = new() { ["mediaType"] = "Video" } },
                new PipelineNodeDto { Id = "t", Type = PipelineNodeTypes.MediaTrim, Bypass = true },
                new PipelineNodeDto { Id = "o", Type = PipelineNodeTypes.SinkSaveAsset }
            ],
            Edges =
            [
                new PipelineEdgeDto { Id = "e1", SourceNodeId = "s", SourcePort = "media", TargetNodeId = "t", TargetPort = "video" },
                new PipelineEdgeDto { Id = "e2", SourceNodeId = "t", SourcePort = "video", TargetNodeId = "o", TargetPort = "media" }
            ]
        };
        PipelineDagValidator.Validate(okBypass, PipelineScope.Generic).IsValid.ShouldBeTrue();

        // Incompatible bypass pass-through (Image -> bypassed FrameCapture -> MediaTrim expecting Video)
        var badBypass = new PipelineGraphDocument
        {
            Nodes =
            [
                new PipelineNodeDto { Id = "s", Type = PipelineNodeTypes.SourceAsset, Params = new() { ["mediaType"] = "Video" } },
                new PipelineNodeDto { Id = "fc", Type = PipelineNodeTypes.MediaFrameCapture, Bypass = true },
                new PipelineNodeDto { Id = "tpl", Type = PipelineNodeTypes.TemplateRun, TemplateId = Guid.NewGuid() }
            ],
            Edges =
            [
                new PipelineEdgeDto { Id = "e1", SourceNodeId = "s", SourcePort = "media", TargetNodeId = "fc", TargetPort = "video" },
                new PipelineEdgeDto { Id = "e2", SourceNodeId = "fc", SourcePort = "image", TargetNodeId = "tpl", TargetPort = "start_image" }
            ]
        };
        var tplId = badBypass.Nodes[2].TemplateId!.Value;
        var ctx = new PipelineValidationContext(
            new Dictionary<Guid, PipelineNodeTemplateInfo> { [tplId] = MakeTemplate(tplId, "i2v-only-img") },
            new Dictionary<Guid, MediaType>(),
            new Dictionary<Guid, MediaType>());
        var r3 = PipelineDagValidator.Validate(badBypass, PipelineScope.Generic, ctx);
        r3.IsValid.ShouldBeFalse();
        r3.Errors.ShouldContain(e => e.Code == "BYPASS_TYPE_MISMATCH");
    }

    [Fact]
    public void Enforces_Film_Reels_Scope_Isolation_And_ExternalImport_Exclusion()
    {
        var filmInReels = new PipelineGraphDocument
        {
            Nodes =
            [
                new PipelineNodeDto { Id = "lb", Type = PipelineNodeTypes.ContextLookbook },
                new PipelineNodeDto { Id = "tk", Type = PipelineNodeTypes.SinkSceneTake }
            ],
            Edges = [new PipelineEdgeDto { Id = "e1", SourceNodeId = "lb", SourcePort = "image", TargetNodeId = "tk", TargetPort = "media" }]
        };
        var r1 = PipelineDagValidator.Validate(filmInReels, PipelineScope.Reels);
        r1.IsValid.ShouldBeFalse();
        r1.Errors.Count(e => e.Code == "SCOPE_VIOLATION").ShouldBe(2);

        var reelInFilm = new PipelineGraphDocument
        {
            Nodes =
            [
                new PipelineNodeDto { Id = "mk", Type = PipelineNodeTypes.ContextMaterialKit },
                new PipelineNodeDto { Id = "rs", Type = PipelineNodeTypes.SinkReelSlot }
            ],
            Edges = [new PipelineEdgeDto { Id = "e1", SourceNodeId = "mk", SourcePort = "image", TargetNodeId = "rs", TargetPort = "media" }]
        };
        var r2 = PipelineDagValidator.Validate(reelInFilm, PipelineScope.Film);
        r2.IsValid.ShouldBeFalse();
        r2.Errors.Count(e => e.Code == "SCOPE_VIOLATION").ShouldBe(2);

        var extDoc = new PipelineGraphDocument
        {
            Nodes =
            [
                new PipelineNodeDto { Id = "t", Type = PipelineNodeTypes.TemplateRun, TemplateId = Guid.NewGuid(), TemplateKey = TemplateService.ExternalImportTemplateKey }
            ]
        };
        var r3 = PipelineDagValidator.Validate(extDoc, PipelineScope.Generic);
        r3.IsValid.ShouldBeFalse();
        r3.Errors.ShouldContain(e => e.Code == "EXTERNAL_IMPORT_FORBIDDEN");
    }

    [Fact]
    public void Emits_NonFatal_Template_Version_Drift_And_Sha_Warnings()
    {
        var oldId = Guid.NewGuid();
        var latestId = Guid.NewGuid();
        var oldTpl = MakeTemplate(oldId, "hero-i2v", version: 1, isActive: false, sha: "sha-v1", latestActiveId: latestId, latestActiveVersion: 2);
        var ctx = new PipelineValidationContext(
            new Dictionary<Guid, PipelineNodeTemplateInfo> { [oldId] = oldTpl },
            new Dictionary<Guid, MediaType>(),
            new Dictionary<Guid, MediaType>());

        var doc = new PipelineGraphDocument
        {
            Nodes =
            [
                new PipelineNodeDto { Id = "img", Type = PipelineNodeTypes.SourceAsset, Params = new() { ["mediaType"] = "Image" } },
                new PipelineNodeDto
                {
                    Id = "tpl",
                    Type = PipelineNodeTypes.TemplateRun,
                    TemplateId = oldId,
                    TemplateSha256 = "sha-old-saved",
                    Params = new() { ["prompt"] = "drift check" }
                }
            ],
            Edges = [new PipelineEdgeDto { Id = "e1", SourceNodeId = "img", SourcePort = "media", TargetNodeId = "tpl", TargetPort = "start_image" }]
        };

        var res = PipelineDagValidator.Validate(doc, PipelineScope.Generic, ctx);
        res.IsValid.ShouldBeTrue();
        res.Warnings.ShouldContain(w => w.Code == "TEMPLATE_VERSION_DRIFT" && w.SuggestedTemplateId == latestId);
        res.Warnings.ShouldContain(w => w.Code == "TEMPLATE_SHA_MISMATCH");
    }
}
