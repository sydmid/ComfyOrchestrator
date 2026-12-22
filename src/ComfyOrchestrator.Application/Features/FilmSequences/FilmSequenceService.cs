using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Application.Abstractions.Events;
using ComfyOrchestrator.Application.Abstractions.Persistence;
using ComfyOrchestrator.Application.Abstractions.Queue;
using ComfyOrchestrator.Application.Abstractions.Storage;
using ComfyOrchestrator.Application.Common;
using ComfyOrchestrator.Application.Features.SequenceAssembly;
using ComfyOrchestrator.Application.Features.Templates;
using ComfyOrchestrator.Application.Options;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Application.Features.FilmSequences;

public sealed class FilmSequenceService(
    IStudioDbContext db,
    SequenceAssemblerService assembler,
    IQueueWakeupSignal wakeup,
    IStudioEventBus bus,
    IBlobStorage blobStorage,
    IOptions<StorageOptions> storageOptions,
    IOptions<QueueOptions> queueOpts,
    TimeProvider timeProvider)
{
    public IReadOnlyList<FilmSequenceProfileDto> GetProfiles() =>
        SequenceOutputProfile.All.Select(p => new FilmSequenceProfileDto(p.Id, p.DisplayName, p.Width, p.Height, p.Fps)).ToList();

    public async Task<IReadOnlyList<FilmSequenceSummaryDto>> ListAsync(Guid? sceneBoardId, CancellationToken ct = default)
    {
        var q = db.FilmSequences.AsNoTracking()
            .Include(s => s.SceneBoard)
            .Include(s => s.Shots)
                .ThenInclude(sh => sh.OutputClip)
            .AsQueryable();

        if (sceneBoardId.HasValue)
            q = q.Where(s => s.SceneBoardId == sceneBoardId.Value);

        var list = await q.OrderByDescending(s => s.CreatedAt).ToListAsync(ct);
        return list.Select(s => new FilmSequenceSummaryDto(
            s.Id,
            s.ProjectId,
            s.SceneBoardId,
            s.SceneBoard?.Title,
            s.SceneBoard?.SceneNumber,
            s.Title,
            s.OutputProfile,
            s.ScaleMode.ToString(),
            s.TargetFps,
            s.BurnInSlate,
            s.PreferUpscaled,
            s.Status.ToString(),
            s.ActualDurationSec,
            s.ErrorMessage,
            s.Shots.Count,
            Math.Round(s.Shots.Sum(sh => NleTimelineExporter.ResolveShotDurationSec(sh, sh.OutputClip)), 3),
            s.Status == FilmSequenceStatus.Ready ? $"/api/film-sequences/{s.Id}/video" : null,
            s.CreatedAt,
            s.UpdatedAt)).ToList();
    }

    public async Task<Result<FilmSequenceDetailDto>> CreateAsync(CreateFilmSequenceRequest req, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.Title))
            return Result<FilmSequenceDetailDto>.Validation("Title is required.");

        var scaleMode = SequenceScaleMode.FitLetterbox;
        if (!string.IsNullOrWhiteSpace(req.ScaleMode))
        {
            if (!Enum.TryParse<SequenceScaleMode>(req.ScaleMode, true, out var parsedMode))
                return Result<FilmSequenceDetailDto>.Validation($"Invalid ScaleMode '{req.ScaleMode}'.");
            scaleMode = parsedMode;
        }

        SceneBoard? board = null;
        if (req.SceneBoardId.HasValue)
        {
            board = await db.SceneBoards.AsNoTracking().FirstOrDefaultAsync(b => b.Id == req.SceneBoardId.Value, ct);
            if (board is null)
                return Result<FilmSequenceDetailDto>.NotFound("Scene board not found.");
        }

        var profileId = string.IsNullOrWhiteSpace(req.OutputProfile)
            ? (board?.DefaultOutputProfile ?? "16:9")
            : req.OutputProfile.Trim();
        if (!SequenceOutputProfile.TryResolve(profileId, out var resolvedProfile, req.TargetFps ?? board?.TargetFps) || resolvedProfile is null)
            return Result<FilmSequenceDetailDto>.Validation($"Invalid OutputProfile '{profileId}'.");
        var profile = resolvedProfile;

        var now = timeProvider.GetUtcNow();
        var seq = new FilmSequence
        {
            Id = Guid.CreateVersion7(),
            ProjectId = req.ProjectId ?? board?.ProjectId ?? StudioDefaults.DefaultProjectId,
            SceneBoardId = req.SceneBoardId,
            Title = req.Title.Trim(),
            OutputProfile = profile.Id,
            ScaleMode = scaleMode,
            TargetFps = profile.Fps,
            BurnInSlate = req.BurnInSlate,
            PreferUpscaled = req.PreferUpscaled,
            Status = FilmSequenceStatus.Draft,
            CreatedAt = now,
            UpdatedAt = now
        };

        List<OutputClip> initialClips = [];
        if (req.ClipIds is { Count: > 0 })
        {
            var found = await db.OutputClips.AsNoTracking()
                .Where(c => req.ClipIds.Contains(c.Id) && c.DeletedAt == null)
                .ToDictionaryAsync(c => c.Id, ct);
            foreach (var cid in req.ClipIds)
            {
                if (!found.TryGetValue(cid, out var clip))
                    return Result<FilmSequenceDetailDto>.Validation($"Clip {cid} not found.");
                initialClips.Add(clip);
            }
        }
        else if (req.SceneBoardId.HasValue)
        {
            initialClips = await db.OutputClips.AsNoTracking()
                .Where(c => c.DeletedAt == null && c.SceneBoardId == req.SceneBoardId.Value &&
                            (c.Status == ClipStatus.Approved || c.Status == ClipStatus.Starred))
                .OrderBy(c => c.Id)
                .ToListAsync(ct);
        }

        for (var i = 0; i < initialClips.Count; i++)
        {
            var c = initialClips[i];
            var isStill = c.MediaType == MediaType.Image;
            var durSec = isStill ? 2.0 : Math.Max(0.5, c.DurationMs / 1000.0);
            seq.Shots.Add(new FilmSequenceShot
            {
                Id = Guid.CreateVersion7(),
                FilmSequenceId = seq.Id,
                OrderIndex = i,
                OutputClipId = c.Id,
                ShotCode = c.ShotCode ?? $"{board?.SceneNumber ?? "SC01"}_{i + 1:D3}0",
                DirectorNote = c.VisualCueSummary,
                TrimStartSec = 0.0,
                TrimEndSec = isStill ? 0.0 : Math.Round(durSec, 3),
                HoldDurationSec = isStill ? 2.0 : Math.Round(durSec, 3),
                CreatedAt = now
            });
        }

        db.FilmSequences.Add(seq);
        await db.SaveChangesAsync(ct);

        return Result<FilmSequenceDetailDto>.Ok((await LoadSequenceDetailAsync(seq.Id, ct))!);
    }

    public async Task<Result<FilmSequenceDetailDto>> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var detail = await LoadSequenceDetailAsync(id, ct);
        return detail is null ? Result<FilmSequenceDetailDto>.NotFound("") : Result<FilmSequenceDetailDto>.Ok(detail);
    }

    public async Task<Result<FilmSequenceDetailDto>> UpdateAsync(Guid id, UpdateFilmSequenceRequest req, CancellationToken ct = default)
    {
        var seq = await db.FilmSequences.Include(s => s.Shots).FirstOrDefaultAsync(s => s.Id == id, ct);
        if (seq is null) return Result<FilmSequenceDetailDto>.NotFound("");
        if (seq.Status == FilmSequenceStatus.Assembling)
            return Result<FilmSequenceDetailDto>.Conflict("Film sequence assembly is already in progress.");

        if (!string.IsNullOrWhiteSpace(req.Title))
            seq.Title = req.Title.Trim();

        if (req.ClearSceneBoard)
            seq.SceneBoardId = null;
        else if (req.SceneBoardId.HasValue)
            seq.SceneBoardId = req.SceneBoardId.Value;

        if (!string.IsNullOrWhiteSpace(req.OutputProfile))
        {
            if (!SequenceOutputProfile.TryResolve(req.OutputProfile, out var parsedProfile) || parsedProfile is null)
                return Result<FilmSequenceDetailDto>.Validation($"Invalid OutputProfile '{req.OutputProfile}'.");
            seq.OutputProfile = parsedProfile.Id;
        }

        if (!string.IsNullOrWhiteSpace(req.ScaleMode))
        {
            if (!Enum.TryParse<SequenceScaleMode>(req.ScaleMode, true, out var parsedMode))
                return Result<FilmSequenceDetailDto>.Validation($"Invalid ScaleMode '{req.ScaleMode}'.");
            seq.ScaleMode = parsedMode;
        }

        if (req.TargetFps.HasValue && req.TargetFps.Value > 0)
            seq.TargetFps = req.TargetFps.Value;
        if (req.BurnInSlate.HasValue)
            seq.BurnInSlate = req.BurnInSlate.Value;
        if (req.PreferUpscaled.HasValue)
            seq.PreferUpscaled = req.PreferUpscaled.Value;

        var now = timeProvider.GetUtcNow();

        if (req.Shots is not null)
        {
            var clipIds = req.Shots.Select(s => s.OutputClipId).Distinct().ToList();
            var clips = await db.OutputClips.AsNoTracking()
                .Where(c => clipIds.Contains(c.Id) && c.DeletedAt == null)
                .ToDictionaryAsync(c => c.Id, ct);

            for (var i = 0; i < req.Shots.Count; i++)
            {
                var s = req.Shots[i];
                if (!clips.TryGetValue(s.OutputClipId, out var clip))
                    return Result<FilmSequenceDetailDto>.Validation($"Clip {s.OutputClipId} not found.");

                if (clip.MediaType == MediaType.Image)
                {
                    if (s.HoldDurationSec < 0.2 || s.HoldDurationSec > 60.0)
                        return Result<FilmSequenceDetailDto>.Validation($"Invalid HoldDurationSec ({s.HoldDurationSec}) on still shot {i}.");
                }
                else
                {
                    var maxSec = clip.DurationMs / 1000.0;
                    if (s.TrimStartSec < 0 || s.TrimEndSec <= s.TrimStartSec || (maxSec > 0 && s.TrimEndSec > maxSec + 0.05))
                        return Result<FilmSequenceDetailDto>.Validation($"Invalid trim range on shot {i} ({s.TrimStartSec:0.###}..{s.TrimEndSec:0.###}s, clip duration {maxSec:0.###}s).");
                }
            }

            db.FilmSequenceShots.RemoveRange(seq.Shots);
            seq.Shots.Clear();

            for (var i = 0; i < req.Shots.Count; i++)
            {
                var s = req.Shots[i];
                var clip = clips[s.OutputClipId];
                var isStill = clip.MediaType == MediaType.Image;
                db.FilmSequenceShots.Add(new FilmSequenceShot
                {
                    Id = Guid.CreateVersion7(),
                    FilmSequenceId = seq.Id,
                    OrderIndex = i,
                    OutputClipId = s.OutputClipId,
                    ShotCode = string.IsNullOrWhiteSpace(s.ShotCode) ? $"Shot_{i + 1:D3}" : s.ShotCode.Trim(),
                    DirectorNote = string.IsNullOrWhiteSpace(s.DirectorNote) ? null : s.DirectorNote.Trim(),
                    TrimStartSec = isStill ? 0.0 : Math.Round(s.TrimStartSec, 3),
                    TrimEndSec = isStill ? 0.0 : Math.Round(s.TrimEndSec, 3),
                    HoldDurationSec = isStill ? Math.Round(s.HoldDurationSec, 3) : Math.Round(s.TrimEndSec - s.TrimStartSec, 3),
                    CreatedAt = now
                });
            }

            seq.Status = FilmSequenceStatus.Draft;
            seq.ErrorMessage = null;
            if (!string.IsNullOrWhiteSpace(seq.OutputMp4Path))
            {
                try
                {
                    await blobStorage.DeleteAsync(BlobKeys.Normalize(seq.OutputMp4Path), ct);
                }
                catch { /* ignore */ }
            }
            seq.OutputMp4Path = null;
            seq.ActualDurationSec = null;
        }

        seq.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        return Result<FilmSequenceDetailDto>.Ok((await LoadSequenceDetailAsync(id, ct))!);
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var seq = await db.FilmSequences.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (seq is null) return Result.NotFound("");
        if (seq.Status == FilmSequenceStatus.Assembling)
            return Result.Conflict("Film sequence assembly is already in progress.");

        db.FilmSequences.Remove(seq);
        await db.SaveChangesAsync(ct);

        await blobStorage.DeletePrefixAsync($"sequences/{id:N}/", ct);

        return Result.Ok();
    }

    public async Task<Result<UpscaleSequenceShotsResponse>> UpscaleShotsAsync(Guid id, UpscaleSequenceShotsRequest req, CancellationToken ct = default)
    {
        var seq = await db.FilmSequences
            .Include(s => s.Shots)
                .ThenInclude(sh => sh.OutputClip)
            .FirstOrDefaultAsync(s => s.Id == id, ct);
        if (seq is null) return Result<UpscaleSequenceShotsResponse>.NotFound("Film sequence not found.");

        var tpl = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.UpscaleTemplateId, ct);
        if (tpl is null) return Result<UpscaleSequenceShotsResponse>.NotFound("Upscale workflow template not found.");

        var desc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(tpl.DescriptorJson, TemplateJsonOptions.Default)!;
        var mediaBinding = desc.Bindings.FirstOrDefault(b => b.Type == "media");
        var hasPromptBinding = desc.Bindings.Any(b => b.Name == "prompt");
        var hasSeedBinding = desc.Bindings.Any(b => b.Type == "seed");
        var hasVideoPathBinding = desc.Bindings.Any(b => b.Name == "video_path");

        var uniqueClips = seq.Shots
            .Where(sh => sh.OutputClip is not null && sh.OutputClip.DeletedAt == null && sh.OutputClip.MediaType == MediaType.Video)
            .Select(sh => sh.OutputClip!)
            .DistinctBy(c => c.Id)
            .ToList();

        var maxOrder = await db.Jobs.MaxAsync(j => (long?)j.QueueOrder, ct) ?? 0L;
        var now = timeProvider.GetUtcNow();
        var jobIds = new List<Guid>();
        var skippedCount = 0;
        var pendingAssetsBySha = new Dictionary<string, Asset>(StringComparer.OrdinalIgnoreCase);

        foreach (var clip in uniqueClips)
        {
            if (clip.UpscaleStatus is ClipUpscaleStatus.Ready or ClipUpscaleStatus.Queued or ClipUpscaleStatus.Running)
            {
                skippedCount++;
                continue;
            }

            Asset? boundAsset = null;
            if (mediaBinding is not null)
            {
                if (!pendingAssetsBySha.TryGetValue(clip.Sha256, out boundAsset))
                {
                    boundAsset = await db.Assets.IgnoreQueryFilters().FirstOrDefaultAsync(a => a.Sha256 == clip.Sha256, ct);
                    if (boundAsset is not null && boundAsset.DeletedAt is not null)
                    {
                        boundAsset.DeletedAt = null;
                        boundAsset.SceneBoardId ??= clip.SceneBoardId;
                        boundAsset.ShotCode ??= clip.ShotCode;
                        pendingAssetsBySha[clip.Sha256] = boundAsset;
                    }
                }

                if (boundAsset is null)
                {
                    boundAsset = new Asset
                    {
                        Id = Guid.CreateVersion7(),
                        ProjectId = clip.ProjectId,
                        MediaType = MediaType.Video,
                        OriginalFileName = clip.SourceFile,
                        StoragePath = clip.StoragePath,
                        Sha256 = clip.Sha256,
                        SizeBytes = clip.SizeBytes,
                        MimeType = "video/mp4",
                        Width = clip.Width,
                        Height = clip.Height,
                        DurationMs = clip.DurationMs,
                        Fps = clip.Fps,
                        HasAudio = clip.HasAudio,
                        ThumbPath = clip.PosterPath,
                        Origin = AssetOrigin.Generated,
                        DerivedFromClipId = clip.Id,
                        Label = $"Upscale source {clip.Id:N}",
                        SceneBoardId = clip.SceneBoardId,
                        ShotCode = clip.ShotCode,
                        CreatedAt = now
                    };
                    db.Assets.Add(boundAsset);
                    pendingAssetsBySha[clip.Sha256] = boundAsset;
                }
            }

            var resolvedParams = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
            if (hasPromptBinding) resolvedParams["prompt"] = JsonValue.Create(clip.Prompt);
            if (hasSeedBinding) resolvedParams["seed"] = JsonValue.Create(clip.Seed ?? 42L);
            if (hasVideoPathBinding) resolvedParams["video_path"] = JsonValue.Create(clip.StoragePath);

            var mediaRefs = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            if (mediaBinding is not null && boundAsset is not null)
                mediaRefs[mediaBinding.Name] = [$"{boundAsset.Id:N}.mp4"];

            try
            {
                TemplateBinder.Bind(JsonNode.Parse(tpl.WorkflowJson)!.AsObject(), desc, resolvedParams, mediaRefs);
            }
            catch (TemplateBindException ex)
            {
                return Result<UpscaleSequenceShotsResponse>.Validation($"Upscale template bind failed: {ex.Message}");
            }

            maxOrder += 1024L;
            var job = new Job
            {
                Id = Guid.CreateVersion7(),
                ProjectId = clip.ProjectId,
                TemplateId = tpl.Id,
                ParamsJson = JsonSerializer.Serialize(resolvedParams),
                Label = $"Upscale · {clip.ShotCode ?? clip.Id.ToString("N")[..8]}",
                State = JobState.Pending,
                QueueOrder = maxOrder,
                MaxAttempts = queueOpts.Value.MaxAttempts,
                SceneBoardId = clip.SceneBoardId,
                ShotCode = clip.ShotCode,
                SourceClipIdForUpscale = clip.Id,
                CreatedAt = now,
                UpdatedAt = now
            };
            if (mediaBinding is not null && boundAsset is not null)
                job.Assets.Add(new JobAsset { JobId = job.Id, Role = mediaBinding.Name, Ordinal = 0, AssetId = boundAsset.Id });

            db.Jobs.Add(job);
            clip.UpscaleStatus = ClipUpscaleStatus.Queued;
            clip.UpscaleJobId = job.Id;
            jobIds.Add(job.Id);
        }

        await db.SaveChangesAsync(ct);
        if (jobIds.Count > 0)
            wakeup.Wake();

        foreach (var jid in jobIds)
        {
            await bus.PublishJobChangedAsync(new JobChangedEvent(
                bus.NextSeq(), jid, null, JobState.Pending.ToString(), 0, null, null, maxOrder), ct);
        }

        return Result<UpscaleSequenceShotsResponse>.Ok(new UpscaleSequenceShotsResponse(jobIds.Count, skippedCount, jobIds));
    }

    public async Task<Result<FilmSequenceDetailDto>> AssembleAsync(Guid id, AssembleFilmSequenceRequest? req, CancellationToken ct = default)
    {
        var seq = await db.FilmSequences
            .Include(s => s.Shots)
                .ThenInclude(sh => sh.OutputClip)
            .FirstOrDefaultAsync(s => s.Id == id, ct);
        if (seq is null) return Result<FilmSequenceDetailDto>.NotFound("");
        if (seq.Status == FilmSequenceStatus.Assembling)
            return Result<FilmSequenceDetailDto>.Conflict("Film sequence assembly is already in progress.");

        var orderedShots = seq.Shots.OrderBy(s => s.OrderIndex).ToList();
        if (orderedShots.Count == 0)
            return Result<FilmSequenceDetailDto>.Validation("Cannot assemble a sequence with zero shots.");

        seq.Status = FilmSequenceStatus.Assembling;
        seq.ErrorMessage = null;
        seq.UpdatedAt = timeProvider.GetUtcNow();
        await db.SaveChangesAsync(ct);

        try
        {
            var preferUpscaled = req?.PreferUpscaled ?? seq.PreferUpscaled;
            var burnInSlate = req?.BurnInSlate ?? seq.BurnInSlate;
            var profile = SequenceOutputProfile.Resolve(seq.OutputProfile, seq.TargetFps);

            var slotInputs = new List<SequenceSlotInput>(orderedShots.Count);
            var leases = new List<BlobScratchLease>(orderedShots.Count);
            SequenceAssemblyResult assembly;
            try
            {
                foreach (var shot in orderedShots)
                {
                    var clip = shot.OutputClip
                        ?? throw new InvalidOperationException($"Shot {shot.OrderIndex} is missing its OutputClip.");

                    var upscaledKey = !string.IsNullOrWhiteSpace(clip.UpscaledFilePath)
                        ? BlobKeys.Normalize(clip.UpscaledFilePath)
                        : null;
                    var useUpscaled = preferUpscaled &&
                        clip.MediaType == MediaType.Video &&
                        clip.UpscaleStatus == ClipUpscaleStatus.Ready &&
                        upscaledKey is not null &&
                        await blobStorage.ExistsAsync(upscaledKey, ct);

                    var chosenKey = useUpscaled ? upscaledKey! : BlobKeys.Normalize(clip.StoragePath);
                    var lease = await blobStorage.MaterializeToTempFileAsync(chosenKey, ct);
                    leases.Add(lease);

                    slotInputs.Add(new SequenceSlotInput(
                        OrderIndex: shot.OrderIndex,
                        AbsFilePath: lease.FilePath,
                        MediaType: clip.MediaType,
                        ClipDurationSec: clip.DurationMs / 1000.0,
                        TrimStartSec: shot.TrimStartSec,
                        TrimEndSec: shot.TrimEndSec,
                        HoldDurationSec: shot.HoldDurationSec,
                        ShotLabel: !string.IsNullOrWhiteSpace(shot.ShotCode) ? shot.ShotCode! : $"Shot {shot.OrderIndex + 1}",
                        Seed: clip.Seed,
                        TemplateKey: clip.TemplateKey));
                }

                assembly = await assembler.AssembleAsync(
                    new SequenceAssemblyRequest(
                        OutputRelDir: $"sequences/{seq.Id:N}",
                        OutputFileName: "animatic.mp4",
                        OutputProfile: profile,
                        ScaleMode: seq.ScaleMode,
                        BurnInSlate: burnInSlate,
                        StripAudio: true),
                    slotInputs,
                    ct);
            }
            finally
            {
                foreach (var lease in leases)
                    await lease.DisposeAsync();
            }

            seq.Status = FilmSequenceStatus.Ready;
            seq.OutputMp4Path = assembly.RelMp4Path;
            seq.ActualDurationSec = assembly.ActualDurationSec;
            seq.ErrorMessage = null;
            seq.UpdatedAt = timeProvider.GetUtcNow();
            await db.SaveChangesAsync(ct);

            var videoUrl = $"/api/film-sequences/{seq.Id}/video";
            await bus.PublishFilmSequenceAssembledAsync(new FilmSequenceAssembledEvent(
                bus.NextSeq(), seq.Id, seq.Status.ToString(), seq.ActualDurationSec, videoUrl), ct);

            return Result<FilmSequenceDetailDto>.Ok((await LoadSequenceDetailAsync(seq.Id, ct))!);
        }
        catch (Exception ex)
        {
            seq.Status = FilmSequenceStatus.Failed;
            seq.ErrorMessage = ex.Message;
            seq.UpdatedAt = timeProvider.GetUtcNow();
            await db.SaveChangesAsync(ct);

            await bus.PublishFilmSequenceAssemblyFailedAsync(new FilmSequenceAssemblyFailedEvent(
                bus.NextSeq(), seq.Id, ex.Message), ct);

            return Result<FilmSequenceDetailDto>.Problem("Film sequence assembly failed", ex.Message);
        }
    }

    public async Task<Result<(StoredFileResponse File, string DownloadName)>> GetVideoFileAsync(Guid id, CancellationToken ct = default)
    {
        var seq = await db.FilmSequences.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
        if (seq is null || string.IsNullOrWhiteSpace(seq.OutputMp4Path))
            return Result<(StoredFileResponse, string)>.NotFound("");

        var key = BlobKeys.Normalize(seq.OutputMp4Path);
        if (!await blobStorage.ExistsAsync(key, ct)) return Result<(StoredFileResponse, string)>.NotFound("");

        return Result<(StoredFileResponse, string)>.Ok((
            new StoredFileResponse(key, "video/mp4", EnableRangeProcessing: true, AbsolutePath: blobStorage.TryGetLocalPath(key)),
            $"{seq.Id:N}_animatic.mp4"));
    }

    public async Task<Result<ExportDownloadResult>> ExportOtioAsync(Guid id, string? uriMode, CancellationToken ct = default)
    {
        var seq = await db.FilmSequences.AsNoTracking()
            .Include(s => s.Shots)
                .ThenInclude(sh => sh.OutputClip)
            .FirstOrDefaultAsync(s => s.Id == id, ct);
        if (seq is null) return Result<ExportDownloadResult>.NotFound("");
        if (seq.Status == FilmSequenceStatus.Assembling)
            return Result<ExportDownloadResult>.Conflict("Film sequence assembly is already in progress.");

        var relative = string.Equals(uriMode, "relative", StringComparison.OrdinalIgnoreCase);
        var ordered = seq.Shots.OrderBy(s => s.OrderIndex).ToList();
        if (ordered.Count == 0)
            return Result<ExportDownloadResult>.Validation("Cannot export .otio for a sequence with zero shots.");
        var mediaRoot = Path.GetFullPath(storageOptions.Value.MediaRoot);
        var json = NleTimelineExporter.BuildOtioJson(seq, ordered, mediaRoot, relative);
        return Result<ExportDownloadResult>.Ok(new ExportDownloadResult(Encoding.UTF8.GetBytes(json), "application/json", $"{seq.Id:N}.otio"));
    }

    public async Task<Result<ExportDownloadResult>> ExportEdlAsync(Guid id, CancellationToken ct = default)
    {
        var seq = await db.FilmSequences.AsNoTracking()
            .Include(s => s.Shots)
                .ThenInclude(sh => sh.OutputClip)
            .FirstOrDefaultAsync(s => s.Id == id, ct);
        if (seq is null) return Result<ExportDownloadResult>.NotFound("");
        if (seq.Status == FilmSequenceStatus.Assembling)
            return Result<ExportDownloadResult>.Conflict("Film sequence assembly is already in progress.");

        var ordered = seq.Shots.OrderBy(s => s.OrderIndex).ToList();
        if (ordered.Count == 0)
            return Result<ExportDownloadResult>.Validation("Cannot export .edl for a sequence with zero shots.");
        var mediaRoot = Path.GetFullPath(storageOptions.Value.MediaRoot);
        var edl = NleTimelineExporter.BuildCmx3600Edl(seq, ordered, mediaRoot);
        return Result<ExportDownloadResult>.Ok(new ExportDownloadResult(Encoding.UTF8.GetBytes(edl), "text/plain", $"{seq.Id:N}.edl"));
    }

    public async Task<Result<ExportDownloadResult>> ExportShotListAsync(Guid id, CancellationToken ct = default)
    {
        var seq = await db.FilmSequences.AsNoTracking()
            .Include(s => s.Shots)
                .ThenInclude(sh => sh.OutputClip)
            .FirstOrDefaultAsync(s => s.Id == id, ct);
        if (seq is null) return Result<ExportDownloadResult>.NotFound("");
        if (seq.Status == FilmSequenceStatus.Assembling)
            return Result<ExportDownloadResult>.Conflict("Film sequence assembly is already in progress.");

        var ordered = seq.Shots.OrderBy(s => s.OrderIndex).ToList();
        if (ordered.Count == 0)
            return Result<ExportDownloadResult>.Validation("Cannot export shot list for a sequence with zero shots.");
        var mediaRoot = Path.GetFullPath(storageOptions.Value.MediaRoot);
        var json = NleTimelineExporter.BuildShotListJson(seq, ordered, mediaRoot);
        return Result<ExportDownloadResult>.Ok(new ExportDownloadResult(Encoding.UTF8.GetBytes(json), "application/json", $"{seq.Id:N}_shotlist.json"));
    }

    private async Task<FilmSequenceDetailDto?> LoadSequenceDetailAsync(Guid id, CancellationToken ct)
    {
        var s = await db.FilmSequences.AsNoTracking()
            .Include(x => x.SceneBoard)
            .Include(x => x.Shots)
                .ThenInclude(sh => sh.OutputClip)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s is null) return null;

        var orderedShots = s.Shots.OrderBy(sh => sh.OrderIndex).ToList();
        return new FilmSequenceDetailDto(
            s.Id,
            s.ProjectId,
            s.SceneBoardId,
            s.SceneBoard is null ? null : new FilmSequenceSceneBoardDto(s.SceneBoard.Id, s.SceneBoard.SceneNumber, s.SceneBoard.Title),
            s.Title,
            s.OutputProfile,
            s.ScaleMode.ToString(),
            s.TargetFps,
            s.BurnInSlate,
            s.PreferUpscaled,
            s.Status.ToString(),
            s.ActualDurationSec,
            s.ErrorMessage,
            Math.Round(orderedShots.Sum(sh => NleTimelineExporter.ResolveShotDurationSec(sh, sh.OutputClip)), 3),
            s.Status == FilmSequenceStatus.Ready ? $"/api/film-sequences/{s.Id}/video" : null,
            $"/api/film-sequences/{s.Id}/export.otio",
            $"/api/film-sequences/{s.Id}/export.edl",
            $"/api/film-sequences/{s.Id}/export-shotlist.json",
            s.CreatedAt,
            s.UpdatedAt,
            orderedShots.Select(sh => new FilmSequenceShotDto(
                sh.Id,
                sh.OrderIndex,
                sh.OutputClipId,
                sh.ShotCode,
                sh.DirectorNote,
                sh.TrimStartSec,
                sh.TrimEndSec,
                sh.HoldDurationSec,
                sh.OutputClip is null ? null : new FilmSequenceShotClipDto(
                    sh.OutputClip.Id,
                    sh.OutputClip.MediaType.ToString(),
                    sh.OutputClip.Prompt,
                    sh.OutputClip.Seed,
                    sh.OutputClip.DurationMs,
                    sh.OutputClip.Width,
                    sh.OutputClip.Height,
                    sh.OutputClip.Status.ToString(),
                    sh.OutputClip.UpscaleStatus.ToString(),
                    sh.OutputClip.UpscaledWidth,
                    sh.OutputClip.UpscaledHeight,
                    $"/api/clips/{sh.OutputClip.Id}/video",
                    $"/api/clips/{sh.OutputClip.Id}/media",
                    $"/api/clips/{sh.OutputClip.Id}/poster"))).ToList());
    }
}
