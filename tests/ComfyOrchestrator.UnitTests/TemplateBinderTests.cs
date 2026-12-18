using System.Text.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Application.Features.Templates;
using Shouldly;
using Xunit;

namespace ComfyOrchestrator.UnitTests;

[Trait("Category", "Unit")]
public sealed class TemplateBinderTests
{
    private static string LoadFixture(string name)
    {
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "fixtures", "workflows", name));
        if (!File.Exists(path))
            path = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "tests", "fixtures", "workflows", name));
        return File.ReadAllText(path);
    }

    [Fact]
    public void Validate_Mock_T2v_And_I2v_Pass_All_Rules()
    {
        var t2v = TemplateValidator.Validate(LoadFixture("mock_t2v.api.json"), LoadFixture("mock_t2v.descriptor.json"));
        t2v.IsValid.ShouldBeTrue(string.Join("; ", t2v.Errors));

        var i2v = TemplateValidator.Validate(LoadFixture("mock_i2v.api.json"), LoadFixture("mock_i2v.descriptor.json"));
        i2v.IsValid.ShouldBeTrue(string.Join("; ", i2v.Errors));
    }

    [Fact]
    public void Validate_Rejects_UiFormat_Links_MissingNode_And_InvalidSchema()
    {
        var desc = LoadFixture("mock_t2v.descriptor.json");

        // V1: UI format rejected
        var uiRes = TemplateValidator.Validate("""{"nodes":[],"links":[]}""", desc);
        uiRes.IsValid.ShouldBeFalse();
        uiRes.Errors.ShouldContain(e => e.Contains("V1"));

        // V4: Link input target rejected
        var wf = JsonNode.Parse(LoadFixture("mock_t2v.api.json"))!.AsObject();
        var badDesc = JsonNode.Parse(desc)!.AsObject();
        badDesc["bindings"]![0]!["targets"]![0]!["ref"] = "3.positive"; // link ["1", 0]
        var linkRes = TemplateValidator.Validate(wf.ToJsonString(), badDesc.ToJsonString());
        linkRes.IsValid.ShouldBeFalse();
        linkRes.Errors.ShouldContain(e => e.Contains("V4"));

        // V8: Output selector missing node
        var badOutDesc = JsonNode.Parse(desc)!.AsObject();
        badOutDesc["outputs"]![0]!["node"]!["id"] = "999";
        var outRes = TemplateValidator.Validate(wf.ToJsonString(), badOutDesc.ToJsonString());
        outRes.IsValid.ShouldBeFalse();
        outRes.Errors.ShouldContain(e => e.Contains("V8"));
    }

    [Fact]
    public void Bind_Applies_Params_Computed_And_Preserves_Untargeted_Nodes()
    {
        var wf = JsonNode.Parse(LoadFixture("mock_t2v.api.json"))!.AsObject();
        var desc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(
            LoadFixture("mock_t2v.descriptor.json"), TemplateJsonOptions.Default)!;

        var result = TemplateBinder.Bind(wf, desc, new Dictionary<string, JsonNode?>
        {
            ["prompt"] = JsonValue.Create("neon samurai"),
            ["seed"] = JsonValue.Create(12345L),
            ["steps"] = JsonValue.Create(20),
            ["duration"] = JsonValue.Create(15.0),
            ["aspect_ratio"] = JsonValue.Create("9:16"),
            ["megapixels"] = JsonValue.Create(0.5)
        });

        result.Workflow["1"]!["inputs"]!["text"]!.GetValue<string>().ShouldBe("neon samurai");
        result.Workflow["3"]!["inputs"]!["seed"]!.GetValue<long>().ShouldBe(12345L);
        result.Workflow["3"]!["inputs"]!["steps"]!.GetValue<int>().ShouldBe(20);

        // 15s * 24fps = 360, snap 8 -> 360 + 1 = 361
        result.Workflow["2"]!["inputs"]!["length"]!.GetValue<int>().ShouldBe(361);

        // 0.5 MP @ 9:16, multiple of 16 -> 528 x 944
        var w = result.Workflow["2"]!["inputs"]!["width"]!.GetValue<int>();
        var h = result.Workflow["2"]!["inputs"]!["height"]!.GetValue<int>();
        (w % 16).ShouldBe(0);
        (h % 16).ShouldBe(0);
        h.ShouldBeGreaterThan(w);

        // Un-targeted links on sampler preserved byte-identically
        result.Workflow["3"]!["inputs"]!["positive"]!.ToJsonString().ShouldBe("""["1",0]""");
        result.Workflow["5"]!["inputs"]!["video"]!.ToJsonString().ShouldBe("""["3",0]""");
    }

    [Fact]
    public void Bind_JsonPath_And_Ref_Produce_Identical_Workflow()
    {
        var wf = JsonNode.Parse(LoadFixture("mock_t2v.api.json"))!.AsObject();
        var descRef = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(
            LoadFixture("mock_t2v.descriptor.json"), TemplateJsonOptions.Default)!;

        var descJsonPathNode = JsonNode.Parse(LoadFixture("mock_t2v.descriptor.json"))!.AsObject();
        descJsonPathNode["bindings"]![0]!["targets"]![0] = new JsonObject
        {
            ["jsonPath"] = "$['1'].inputs.text"
        };
        var descJsonPath = descJsonPathNode.Deserialize<WorkflowTemplateDescriptor>(TemplateJsonOptions.Default)!;

        var p = new Dictionary<string, JsonNode?>
        {
            ["prompt"] = JsonValue.Create("same prompt"),
            ["seed"] = JsonValue.Create(777L)
        };

        var r1 = TemplateBinder.Bind(wf, descRef, p);
        var r2 = TemplateBinder.Bind(wf, descJsonPath, p);
        r1.Workflow.ToJsonString().ShouldBe(r2.Workflow.ToJsonString());
    }

    [Fact]
    public void Bind_Shortens_Long_Filename_Prefix_While_Preserving_Full_Prompt_And_Subfolders()
    {
        var wf = JsonNode.Parse(LoadFixture("mock_t2v.api.json"))!.AsObject();
        var descNode = JsonNode.Parse(LoadFixture("mock_t2v.descriptor.json"))!.AsObject();
        // Simulate a template that also binds prompt into SaveVideo/SaveImage filename_prefix
        descNode["bindings"]![0]!["targets"]!.AsArray().Add(new JsonObject { ["ref"] = "5.filename_prefix" });
        var desc = descNode.Deserialize<WorkflowTemplateDescriptor>(TemplateJsonOptions.Default)!;

        var longPrompt = "Photorealistic vertical 9:16 POV interior video, a person's hand smoothly interacting with a minimalist modern installation of Smart PDLC Switchable Glass in a sunlit room, crisp light refraction, specular glass reflections, subtle internal depth, slow optical camera move, locked geometry, sharp material texture, zero shimmer, no text, no watermarks, no dissolves.";

        var result = TemplateBinder.Bind(wf, desc, new Dictionary<string, JsonNode?>
        {
            ["prompt"] = JsonValue.Create(longPrompt),
            ["seed"] = JsonValue.Create(42L)
        });

        // Full prompt is preserved on the text encoder
        result.Workflow["1"]!["inputs"]!["text"]!.GetValue<string>().ShouldBe(longPrompt);

        // filename_prefix is automatically shortened well below Linux's 255-byte NAME_MAX
        var prefix = result.Workflow["5"]!["inputs"]!["filename_prefix"]!.GetValue<string>();
        System.Text.Encoding.UTF8.GetByteCount(prefix).ShouldBeLessThanOrEqualTo(100);
        prefix.ShouldStartWith("Photorealistic vertical 9:16");

        // Subfolder paths preserve folder structure and short prefixes are untouched
        TemplateBinder.ShortenOutputPrefix("orch-live").ShouldBe("orch-live");
        var withFolder = TemplateBinder.ShortenOutputPrefix($"reels/{longPrompt}");
        withFolder.ShouldStartWith("reels/");
        System.Text.Encoding.UTF8.GetByteCount(withFolder.Split('/')[1]).ShouldBeLessThanOrEqualTo(100);
    }
}
