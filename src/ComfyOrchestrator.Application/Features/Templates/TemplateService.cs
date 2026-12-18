using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Application.Abstractions.Comfy;
using ComfyOrchestrator.Application.Abstractions.Events;
using ComfyOrchestrator.Application.Abstractions.Persistence;
using ComfyOrchestrator.Application.Abstractions.Queue;
using ComfyOrchestrator.Application.Abstractions.Server;
using ComfyOrchestrator.Application.Common;
using ComfyOrchestrator.Application.Options;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Application.Features.Templates;

public sealed class TemplateService(
    IStudioDbContext db,
    IComfyGateway comfy,
    IServerStatusMonitor serverMonitor,
    IQueueWakeupSignal wakeup,
    IStudioEventBus bus,
    IOptions<QueueOptions> queueOpts,
    TimeProvider timeProvider)
{
    public const string ExternalImportTemplateKey = "__external-import";

    private static readonly HashSet<string> ModelComboInputKeys = new(StringComparer.Ordinal)
    {
        "unet_name", "clip_name", "vae_name", "ckpt_name", "lora_name", "control_net_name"
    };
    public string GetSchema() => TemplateDescriptorSchema.V1;

    public ValidateTemplateResponse Validate(ImportTemplateRequest req)
    {
        var res = TemplateValidator.Validate(req.WorkflowJson, req.DescriptorJson);
        return new ValidateTemplateResponse(res.IsValid, res.Errors, res.Warnings);
    }

    public async Task<Result<TemplateDto>> ImportAsync(ImportTemplateRequest req, CancellationToken ct = default)
    {
        var res = TemplateValidator.Validate(req.WorkflowJson, req.DescriptorJson);
        if (!res.IsValid || res.Descriptor is null)
        {
            return Result<TemplateDto>.Validation(
                "Template validation failed",
                payload: new
                {
                    error = "Template validation failed",
                    errors = res.Errors,
                    warnings = res.Warnings
                });
        }

        var desc = res.Descriptor;
        var sha = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(req.WorkflowJson)));

        var existingVersions = await db.WorkflowTemplates
            .Where(t => t.Key == desc.Key)
            .ToListAsync(ct);

        var nextVersion = existingVersions.Count == 0 ? 1 : existingVersions.Max(t => t.Version) + 1;
        if (req.Activate)
        {
            foreach (var old in existingVersions.Where(t => t.IsActive))
                old.IsActive = false;
        }

        var kind = desc.Kind.ToLowerInvariant() switch
        {
            "t2v" => TemplateKind.T2v,
            "i2v" => TemplateKind.I2v,
            "r2v" => TemplateKind.R2v,
            _ => TemplateKind.Other
        };

        var entity = new WorkflowTemplate
        {
            Id = Guid.CreateVersion7(),
            Key = desc.Key,
            Version = nextVersion,
            Kind = kind,
            DisplayName = desc.DisplayName ?? desc.Key,
            WorkflowJson = req.WorkflowJson,
            WorkflowSha256 = sha,
            DescriptorJson = req.DescriptorJson,
            DescriptorSchemaVersion = desc.SchemaVersion,
            IsActive = req.Activate,
            Notes = req.Notes,
            CreatedAt = timeProvider.GetUtcNow()
        };

        db.WorkflowTemplates.Add(entity);
        await db.SaveChangesAsync(ct);

        return Result<TemplateDto>.Ok(ToDto(entity, res.Warnings));
    }

    public async Task<IReadOnlyList<TemplateDto>> ListAsync(bool? activeOnly, bool includeInactive = false, CancellationToken ct = default)
    {
        var q = db.WorkflowTemplates.AsNoTracking()
            .Where(t => t.Key != ExternalImportTemplateKey);
        if (activeOnly == true || !includeInactive) q = q.Where(t => t.IsActive);
        var list = await q.OrderBy(t => t.Key).ThenByDescending(t => t.Version).ToListAsync(ct);
        return list.Select(t => ToDto(t, null)).ToList();
    }

    public async Task<Result<SetTemplateActiveResponse>> SetActiveAsync(Guid id, SetTemplateActiveRequest req, CancellationToken ct = default)
    {
        var target = await db.WorkflowTemplates.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (target is null) return Result<SetTemplateActiveResponse>.NotFound("");

        if (target.IsActive != req.IsActive)
        {
            target.IsActive = req.IsActive;
            await db.SaveChangesAsync(ct);
        }

        return Result<SetTemplateActiveResponse>.Ok(new SetTemplateActiveResponse(target.Id, target.IsActive, timeProvider.GetUtcNow()));
    }

    public async Task<Result<TemplateDetailDto>> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var t = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return t is null ? Result<TemplateDetailDto>.NotFound("") : Result<TemplateDetailDto>.Ok(ToDetailDto(t));
    }

    public async Task<Result<TemplateDto>> ActivateAsync(Guid id, CancellationToken ct = default)
    {
        var target = await db.WorkflowTemplates.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (target is null) return Result<TemplateDto>.NotFound("");

        var siblings = await db.WorkflowTemplates.Where(x => x.Key == target.Key && x.IsActive).ToListAsync(ct);
        foreach (var s in siblings) s.IsActive = false;
        target.IsActive = true;
        await db.SaveChangesAsync(ct);
        return Result<TemplateDto>.Ok(ToDto(target, null));
    }

    public async Task<Result<DryRunTemplateResponse>> DryRunAsync(Guid id, DryRunTemplateRequest req, CancellationToken ct = default)
    {
        var t = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (t is null) return Result<DryRunTemplateResponse>.NotFound("");

        var wf = JsonNode.Parse(t.WorkflowJson)!.AsObject();
        var desc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(t.DescriptorJson, TemplateJsonOptions.Default)!;

        var mediaRefs = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        if (req.Assets is not null)
        {
            var allIds = req.Assets.Values.SelectMany(x => x).Distinct().ToList();
            var assets = await db.Assets.AsNoTracking()
                .Where(a => allIds.Contains(a.Id) && a.DeletedAt == null)
                .ToDictionaryAsync(a => a.Id, ct);

            foreach (var (role, ids) in req.Assets)
            {
                var names = new List<string>();
                foreach (var aid in ids)
                {
                    if (!assets.TryGetValue(aid, out var asset))
                        return Result<DryRunTemplateResponse>.Validation($"Asset {aid} not found.");
                    var ext = Path.GetExtension(asset.OriginalFileName);
                    names.Add($"{asset.Sha256[..16]}{ext}");
                }
                mediaRefs[role] = names;
            }
        }

        try
        {
            var bound = TemplateBinder.Bind(wf, desc, req.Parameters, mediaRefs);
            return Result<DryRunTemplateResponse>.Ok(new DryRunTemplateResponse(
                bound.Workflow,
                bound.Writes.Select(w => new DryRunWriteDto(w.Address, w.OldValue, w.NewValue)).ToList(),
                bound.ResolvedParams));
        }
        catch (TemplateBindException ex)
        {
            return Result<DryRunTemplateResponse>.Validation(ex.Message);
        }
    }

    public async Task<ServerCatalogResponse> GetServerCatalogAsync(CancellationToken ct = default)
    {
        JsonObject objInfo;
        try { objInfo = await comfy.GetObjectInfoAsync(ct); }
        catch { objInfo = new JsonObject(); }

        var keys = objInfo.Select(kv => kv.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var isMock = keys.Any(k => k.StartsWith("Mock", StringComparison.OrdinalIgnoreCase)) &&
                     !keys.Contains("KSampler");

        var unets = ExtractComboStrings(objInfo, "UNETLoader", "unet_name")
            .Concat(ExtractComboStrings(objInfo, "MockUNETLoader", "unet_name"))
            .Distinct(StringComparer.Ordinal).ToList();
        var clips = ExtractComboStrings(objInfo, "CLIPLoader", "clip_name");
        var clipTypes = ExtractComboStrings(objInfo, "CLIPLoader", "type");
        var vaes = ExtractComboStrings(objInfo, "VAELoader", "vae_name");
        var checkpoints = ExtractComboStrings(objInfo, "CheckpointLoaderSimple", "ckpt_name");
        var loras = ExtractComboStrings(objInfo, "LoraLoader", "lora_name");
        var samplers = ExtractComboStrings(objInfo, "KSampler", "sampler_name");
        var schedulers = ExtractComboStrings(objInfo, "KSampler", "scheduler");

        var pipelines = new List<string>();
        if (keys.Contains("MiniMaxH3ImageToVideo") || keys.Contains("EmptyMiniMaxH3LatentAV"))
            pipelines.Add("minimax-h3-t2v");
        if (keys.Contains("UNETLoader") && keys.Contains("SaveImage"))
            pipelines.Add("unet-t2i");
        if (keys.Contains("CheckpointLoaderSimple") && keys.Contains("SaveImage"))
            pipelines.Add("checkpoint-t2i");
        if (keys.Contains("MockSampler"))
            pipelines.Add("mock-t2v");

        return new ServerCatalogResponse(
            IsMockServer: isMock,
            ServerMode: serverMonitor.Current.Mode,
            Unets: unets,
            Clips: clips,
            ClipTypes: clipTypes,
            Vaes: vaes,
            Checkpoints: checkpoints,
            Loras: loras,
            Samplers: samplers,
            Schedulers: schedulers,
            DetectedPipelines: pipelines);
    }

    public async Task<Result<CheckServerTemplateResponse>> CheckServerAsync(Guid id, CancellationToken ct = default)
    {
        var t = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (t is null) return Result<CheckServerTemplateResponse>.NotFound("");

        var wf = JsonNode.Parse(t.WorkflowJson)!.AsObject();
        var objInfo = await comfy.GetObjectInfoAsync(ct);
        var classLookup = objInfo.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);

        var requiredClasses = wf.Select(kv => kv.Value?["class_type"]?.GetValue<string>())
            .Where(c => !string.IsNullOrEmpty(c))
            .Distinct(StringComparer.Ordinal)
            .Cast<string>()
            .ToList();

        var isMockTemplate = requiredClasses.Any(c => c.StartsWith("Mock", StringComparison.OrdinalIgnoreCase));
        var missing = requiredClasses.Where(c => !classLookup.ContainsKey(c)).ToList();
        var missingInputs = new List<string>();
        var missingModels = new List<string>();

        foreach (var (nodeId, nodeVal) in wf)
        {
            if (nodeVal is not JsonObject nodeObj) continue;
            var classType = nodeObj["class_type"]?.GetValue<string>();
            if (string.IsNullOrEmpty(classType) || !classLookup.TryGetValue(classType, out var schemaNode) || schemaNode is not JsonObject schemaObj)
                continue;

            var nodeInputs = nodeObj["inputs"] as JsonObject ?? new JsonObject();
            if (schemaObj["input"]?["required"] is not JsonObject reqSchema) continue;

            foreach (var (reqKey, reqSpecNode) in reqSchema)
            {
                if (!nodeInputs.TryGetPropertyValue(reqKey, out var actualVal) || actualVal is null)
                {
                    missingInputs.Add($"Node {nodeId} ({classType}): missing required input '{reqKey}'");
                    continue;
                }

                // Skip linked upstream node outputs ["12", 0]
                if (actualVal is JsonArray) continue;

                if (reqSpecNode is JsonArray specArr && specArr.Count > 0)
                {
                    // 1. Validate COMFY_DYNAMICCOMBO_V3 shape (must be option key string, not nested object)
                    if (specArr[0] is JsonValue typeVal &&
                        typeVal.TryGetValue<string>(out var typeName) &&
                        string.Equals(typeName, "COMFY_DYNAMICCOMBO_V3", StringComparison.Ordinal))
                    {
                        if (actualVal is JsonObject)
                        {
                            missingInputs.Add($"Node {nodeId} ({classType}): input '{reqKey}' expects a COMFY_DYNAMICCOMBO_V3 option string, not a JSON object");
                        }
                        else if (actualVal is JsonValue strNode && strNode.TryGetValue<string>(out var chosenKey) &&
                                 specArr.Count > 1 && specArr[1] is JsonObject metaObj && metaObj["options"] is JsonArray optsArr)
                        {
                            var validKeys = optsArr
                                .Select(o => o?["key"]?.GetValue<string>())
                                .Where(k => !string.IsNullOrEmpty(k))
                                .ToHashSet(StringComparer.Ordinal);
                            if (validKeys.Count > 0 && !validKeys.Contains(chosenKey))
                            {
                                missingInputs.Add($"Node {nodeId} ({classType}): input '{reqKey}' value '{chosenKey}' is not in [{string.Join(", ", validKeys)}]");
                            }
                        }
                    }

                    // 2. Validate model filename COMBO lists
                    if (ModelComboInputKeys.Contains(reqKey) &&
                        specArr[0] is JsonArray comboChoices &&
                        comboChoices.Count > 0 &&
                        actualVal is JsonValue modelVal &&
                        modelVal.TryGetValue<string>(out var modelName))
                    {
                        var available = comboChoices
                            .Select(x => x?.GetValue<string>())
                            .Where(x => !string.IsNullOrEmpty(x))
                            .ToHashSet(StringComparer.Ordinal);
                        if (available.Count > 0 && !available.Contains(modelName))
                        {
                            missingModels.Add($"Node {nodeId} ({classType}): model '{modelName}' not installed on server");
                        }
                    }
                }
            }
        }

        var compatible = missing.Count == 0 && missingInputs.Count == 0 && missingModels.Count == 0;
        return Result<CheckServerTemplateResponse>.Ok(new CheckServerTemplateResponse(
            compatible,
            requiredClasses,
            missing,
            isMockTemplate,
            serverMonitor.Current.Mode,
            missingInputs,
            missingModels));
    }

    public async Task<Result<SmokeTestTemplateResponse>> SmokeTestAsync(
        Guid id,
        SmokeTestTemplateRequest? req,
        CancellationToken ct = default)
    {
        var t = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (t is null) return Result<SmokeTestTemplateResponse>.NotFound("Template not found.");

        // Never mutate saved template JSON — clone before binding
        var wfClone = JsonNode.Parse(t.WorkflowJson)!.AsObject();
        var desc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(t.DescriptorJson, TemplateJsonOptions.Default)!;

        var maxSteps = Math.Clamp(req?.MaxSteps ?? 4, 1, 12);
        var paramDict = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
        var mediaRefs = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var boundAssetList = new List<(string Role, int Ordinal, Guid AssetId)>();

        foreach (var b in desc.Bindings)
        {
            if (b.Type == "media")
            {
                var minReq = b.Media?.Cardinality?.Min ?? (b.Required ? 1 : 0);
                if (minReq > 0)
                {
                    var accepts = b.Media?.Accepts ?? ["Image"];
                    var acceptVideo = accepts.Contains("Video", StringComparer.OrdinalIgnoreCase) &&
                                      !accepts.Contains("Image", StringComparer.OrdinalIgnoreCase);
                    var targetMedia = acceptVideo ? MediaType.Video : MediaType.Image;
                    var sampleAsset = await db.Assets.AsNoTracking()
                        .Where(a => a.DeletedAt == null && a.MediaType == targetMedia)
                        .OrderByDescending(a => a.CreatedAt)
                        .FirstOrDefaultAsync(ct);

                    if (sampleAsset is null)
                        return Result<SmokeTestTemplateResponse>.Validation(
                            $"Template requires a '{b.Name}' ({targetMedia}) asset in Library before running a smoke test.");

                    var ext = Path.GetExtension(sampleAsset.OriginalFileName);
                    if (string.IsNullOrEmpty(ext)) ext = targetMedia == MediaType.Video ? ".mp4" : ".png";
                    mediaRefs[b.Name] = [$"{sampleAsset.Id:N}{ext}"];
                    boundAssetList.Add((b.Name, 0, sampleAsset.Id));
                }
                continue;
            }

            if (b.Name == "prompt" || (b.Type is "text" or "string" && b.Required && b.Default is null))
            {
                var promptText = !string.IsNullOrWhiteSpace(req?.Prompt)
                    ? req!.Prompt!.Trim()
                    : (b.Default?.GetValue<string>() ?? "cinematic studio lighting test shot");
                paramDict[b.Name] = JsonValue.Create(promptText);
            }
            else if (b.Type == "seed")
            {
                paramDict[b.Name] = JsonValue.Create(42L);
            }
            else if (b.Name == "steps" && b.Type == "int")
            {
                var minVal = (int)(b.Constraints?.Min ?? 1);
                var maxVal = (int)(b.Constraints?.Max ?? 100);
                paramDict[b.Name] = JsonValue.Create(Math.Clamp(maxSteps, minVal, maxVal));
            }
            else if (b.Name == "duration" && b.Type is "float" or "int")
            {
                var minDur = b.Constraints?.Min ?? 1.0;
                var clampedDur = Math.Max(minDur, Math.Min(2.0, b.Constraints?.Max ?? 2.0));
                paramDict[b.Name] = b.Type == "int"
                    ? JsonValue.Create((int)Math.Round(clampedDur))
                    : JsonValue.Create(clampedDur);
            }
        }

        BoundWorkflowResult bound;
        try
        {
            bound = TemplateBinder.Bind(wfClone, desc, paramDict, mediaRefs);
        }
        catch (TemplateBindException ex)
        {
            return Result<SmokeTestTemplateResponse>.Validation($"Smoke test bind failed: {ex.Message}");
        }

        // Schedule at front of Pending queue without preempting an in-flight GPU render
        var minPending = await db.Jobs
            .Where(j => j.State == JobState.Pending)
            .MinAsync(j => (long?)j.QueueOrder, ct);
        var queueOrder = (minPending ?? 2048L) - 1024L;
        var now = timeProvider.GetUtcNow();
        var label = $"Smoke Test · {t.DisplayName}";

        var job = new Job
        {
            Id = Guid.CreateVersion7(),
            ProjectId = StudioDefaults.DefaultProjectId,
            TemplateId = t.Id,
            ParamsJson = JsonSerializer.Serialize(paramDict),
            Label = label,
            State = JobState.Pending,
            QueueOrder = queueOrder,
            MaxAttempts = Math.Min(1, queueOpts.Value.MaxAttempts),
            CreatedAt = now,
            UpdatedAt = now
        };
        foreach (var (role, ord, assetId) in boundAssetList)
            job.Assets.Add(new JobAsset { JobId = job.Id, Role = role, Ordinal = ord, AssetId = assetId });

        db.Jobs.Add(job);
        await db.SaveChangesAsync(ct);

        wakeup.Wake();
        await bus.PublishJobChangedAsync(new JobChangedEvent(
            bus.NextSeq(), job.Id, null, job.State.ToString(), 0, null, null, job.QueueOrder, null, null, job.Label), ct);

        return Result<SmokeTestTemplateResponse>.Ok(new SmokeTestTemplateResponse(
            job.Id,
            label,
            queueOrder,
            bound.ResolvedParams));
    }

    private static List<string> ExtractComboStrings(JsonObject objInfo, string classType, string inputKey)
    {
        if (objInfo[classType]?["input"]?["required"]?[inputKey] is JsonArray specArr &&
            specArr.Count > 0 &&
            specArr[0] is JsonArray choices)
        {
            return choices
                .Select(c => c?.GetValue<string>())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Cast<string>()
                .Distinct(StringComparer.Ordinal)
                .ToList();
        }
        return [];
    }

    private static TemplateDto ToDto(WorkflowTemplate t, IReadOnlyList<string>? warnings)
    {
        var desc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(t.DescriptorJson, TemplateJsonOptions.Default);
        return new TemplateDto(
            t.Id,
            t.Key,
            t.Version,
            t.Kind.ToString().ToLowerInvariant(),
            t.DisplayName,
            t.IsActive,
            t.Notes,
            t.CreatedAt,
            desc,
            warnings);
    }

    private static TemplateDetailDto ToDetailDto(WorkflowTemplate t)
    {
        var desc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(t.DescriptorJson, TemplateJsonOptions.Default);
        return new TemplateDetailDto(
            t.Id,
            t.Key,
            t.Version,
            t.Kind.ToString().ToLowerInvariant(),
            t.DisplayName,
            t.IsActive,
            t.Notes,
            t.CreatedAt,
            t.WorkflowSha256,
            JsonNode.Parse(t.WorkflowJson),
            desc);
    }
}
