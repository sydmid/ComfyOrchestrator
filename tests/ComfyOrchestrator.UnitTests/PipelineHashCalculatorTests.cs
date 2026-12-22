using System.Text.Json.Nodes;
using ComfyOrchestrator.Application.Features.Pipelines;
using Shouldly;
using Xunit;

namespace ComfyOrchestrator.UnitTests;

[Trait("Category", "Unit")]
public sealed class PipelineHashCalculatorTests
{
    [Fact]
    public void Hash_Is_Deterministic_Regardless_Of_Param_Or_Input_Order()
    {
        var nodeA = new PipelineNodeDto
        {
            Id = "n1",
            Type = PipelineNodeTypes.TemplateRun,
            Params = new Dictionary<string, JsonNode?>
            {
                ["prompt"] = "neon alley",
                ["steps"] = 8,
                ["seed"] = 42
            }
        };

        var nodeB = new PipelineNodeDto
        {
            Id = "n1",
            Type = PipelineNodeTypes.TemplateRun,
            Params = new Dictionary<string, JsonNode?>
            {
                ["seed"] = 42,
                ["prompt"] = "neon alley",
                ["steps"] = 8
            }
        };

        var inputsA = new Dictionary<string, string> { ["start_image"] = "asset:aaa", ["prompt"] = "val:\"x\"" };
        var inputsB = new Dictionary<string, string> { ["prompt"] = "val:\"x\"", ["start_image"] = "asset:aaa" };

        var h1 = PipelineHashCalculator.ComputeNodeInputHash(nodeA, "SHA256_TPL", inputsA, hasRandomSeed: false);
        var h2 = PipelineHashCalculator.ComputeNodeInputHash(nodeB, "sha256_tpl", inputsB, hasRandomSeed: false);
        h1.ShouldBe(h2);

        // Changing a single param changes hash
        nodeB.Params["steps"] = 12;
        var h3 = PipelineHashCalculator.ComputeNodeInputHash(nodeB, "sha256_tpl", inputsB, hasRandomSeed: false);
        h3.ShouldNotBe(h1);
    }

    [Fact]
    public void Random_Seed_Bypasses_Cache_With_Distinct_Hashes()
    {
        var node = new PipelineNodeDto
        {
            Id = "n1",
            Type = PipelineNodeTypes.TemplateRun,
            Params = new Dictionary<string, JsonNode?> { ["prompt"] = "cinematic" }
        };

        PipelineHashCalculator.IsRandomSeedNode(node, templateHasSeedBinding: true, new Dictionary<string, string>()).ShouldBeTrue();
        PipelineHashCalculator.IsRandomSeedNode(node, templateHasSeedBinding: true, new Dictionary<string, string> { ["seed"] = "val:42" }).ShouldBeFalse();

        node.Params["seed"] = 99;
        PipelineHashCalculator.IsRandomSeedNode(node, templateHasSeedBinding: true, new Dictionary<string, string>()).ShouldBeFalse();

        var h1 = PipelineHashCalculator.ComputeNodeInputHash(node, "tpl", new Dictionary<string, string>(), hasRandomSeed: true);
        var h2 = PipelineHashCalculator.ComputeNodeInputHash(node, "tpl", new Dictionary<string, string>(), hasRandomSeed: true);
        h1.ShouldNotBe(h2);
    }

    [Fact]
    public void Bypass_Flag_And_Upstream_Effective_Inputs_Affect_Hash()
    {
        var node = new PipelineNodeDto
        {
            Id = "trim",
            Type = PipelineNodeTypes.MediaTrim,
            Bypass = false,
            Params = new Dictionary<string, JsonNode?> { ["start_ms"] = 0, ["end_ms"] = 2000 }
        };

        var upstream = new Dictionary<string, string> { ["video"] = "asset:deadbeef" };
        var hNormal = PipelineHashCalculator.ComputeNodeInputHash(node, null, upstream, hasRandomSeed: false);

        node.Bypass = true;
        var hBypass = PipelineHashCalculator.ComputeNodeInputHash(node, null, upstream, hasRandomSeed: false);
        hBypass.ShouldNotBe(hNormal);

        var otherUpstream = new Dictionary<string, string> { ["video"] = "asset:cafebabe" };
        var hOther = PipelineHashCalculator.ComputeNodeInputHash(node, null, otherUpstream, hasRandomSeed: false);
        hOther.ShouldNotBe(hBypass);
    }
}
