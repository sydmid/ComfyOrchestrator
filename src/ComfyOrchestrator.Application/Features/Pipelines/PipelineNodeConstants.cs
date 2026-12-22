namespace ComfyOrchestrator.Application.Features.Pipelines;

public static class PipelineNodeTypes
{
    public const string SourceAsset = "source.asset";
    public const string SourceClip = "source.clip";
    public const string SourcePrompt = "source.prompt";
    public const string SourceParam = "source.param";

    public const string TemplateRun = "template.run";

    public const string MediaFrameCapture = "media.frame_capture";
    public const string MediaTrim = "media.trim";
    public const string MediaAssemble = "media.assemble";

    public const string ContextLookbook = "context.lookbook";
    public const string ContextSceneBoard = "context.scene_board";
    public const string ContextMaterialKit = "context.material_kit";

    public const string SinkSaveAsset = "sink.save_asset";
    public const string SinkSceneTake = "sink.scene_take";
    public const string SinkSequenceClip = "sink.sequence_clip";
    public const string SinkReelSlot = "sink.reel_slot";

    public static bool IsSource(string type) => type.StartsWith("source.", StringComparison.Ordinal);
    public static bool IsSink(string type) => type.StartsWith("sink.", StringComparison.Ordinal);
    public static bool IsContext(string type) => type.StartsWith("context.", StringComparison.Ordinal);
    public static bool IsMediaOp(string type) => type.StartsWith("media.", StringComparison.Ordinal);

    public static bool IsFilmOnly(string type) =>
        type is ContextLookbook or ContextSceneBoard or SinkSceneTake or SinkSequenceClip;

    public static bool IsReelsOnly(string type) =>
        type is ContextMaterialKit or SinkReelSlot;
}

public static class PipelineConstants
{
    public const int CurrentSchemaVersion = 1;
    public const string IntermediateJobLabelPrefix = "Pipeline Intermediate · ";
    public const string FinalJobLabelPrefix = "Pipeline · ";
    public const string IntermediateClipTag = "pipeline-intermediate";
    public const string AutoPromotedAssetTag = "pipeline-auto";
}

public static class PipelinePortTypes
{
    public const string Image = "Image";
    public const string Video = "Video";
    public const string Audio = "Audio";
    public const string Media = "Media";
    public const string Text = "Text";
    public const string String = "String";
    public const string Int = "Int";
    public const string Float = "Float";
    public const string Bool = "Bool";
    public const string Enum = "Enum";
    public const string Seed = "Seed";

    public static string NormalizeDescriptorType(string raw) => raw.Trim().ToLowerInvariant() switch
    {
        "image" => Image,
        "video" => Video,
        "audio" => Audio,
        "media" => Media,
        "text" => Text,
        "string" => String,
        "int" => Int,
        "float" => Float,
        "bool" => Bool,
        "enum" => Enum,
        "seed" => Seed,
        _ => raw.Trim()
    };

    public static bool IsMediaType(string type) =>
        type.Equals(Image, StringComparison.OrdinalIgnoreCase) ||
        type.Equals(Video, StringComparison.OrdinalIgnoreCase) ||
        type.Equals(Audio, StringComparison.OrdinalIgnoreCase) ||
        type.Equals(Media, StringComparison.OrdinalIgnoreCase);

    public static bool AreCompatible(
        string sourceType,
        IReadOnlyList<string>? sourceAccepts,
        string targetType,
        IReadOnlyList<string>? targetAccepts)
    {
        var s = NormalizeDescriptorType(sourceType);
        var t = NormalizeDescriptorType(targetType);

        if (string.Equals(s, t, StringComparison.OrdinalIgnoreCase))
        {
            if (s == Media && targetAccepts is { Count: > 0 } && sourceAccepts is { Count: > 0 })
                return sourceAccepts.Any(a => targetAccepts.Contains(a, StringComparer.OrdinalIgnoreCase));
            return true;
        }

        // Numeric widening
        if (s == Int && t == Float) return true;
        if (s == Seed && t == Int) return true;

        // Text / String compatibility
        if ((s == Text && t == String) || (s == String && t == Text)) return true;
        if (s == Enum && t == String) return true;

        // Concrete media -> Media slot checked against targetAccepts
        if (t == Media && s is Image or Video or Audio)
        {
            if (targetAccepts is null || targetAccepts.Count == 0) return true;
            return targetAccepts.Contains(s, StringComparer.OrdinalIgnoreCase);
        }

        // Generic Media output -> concrete media target (only if accepts overlaps)
        if (s == Media && t is Image or Video or Audio)
        {
            if (sourceAccepts is null || sourceAccepts.Count == 0) return true;
            return sourceAccepts.Contains(t, StringComparer.OrdinalIgnoreCase);
        }

        return false;
    }
}
