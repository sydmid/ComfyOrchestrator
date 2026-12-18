using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Infrastructure.Persistence;
using ComfyOrchestrator.Application.Abstractions.Events;
using ComfyOrchestrator.Application.Abstractions.Media;
using ComfyOrchestrator.Application.Features.Templates;
using ComfyOrchestrator.Application.Options;
using ComfyOrchestrator.Comfy;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using ComfyOrchestrator.Domain.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Infrastructure.Queue;

public sealed class IngestPipeline(
    IComfyUiClient comfyClient,
    IMediaTool mediaTool,
    IOptions<StorageOptions> storageOptions,
    IStudioEventBus eventBus,
    TimeProvider timeProvider,
    ILogger<IngestPipeline> logger)
{
    public async Task IngestJobRunAsync(
        StudioDbContext db,
        Job job,
        JobRun run,
        HistoryEntryDto history,
        WorkflowTemplate template,
        CancellationToken ct)
    {
        // Idempotency guard: if OutputClip already exists for this JobRun, just finalize job state
        if (job.SourceClipIdForUpscale is Guid upscaleClipId)
        {
            await IngestUpscaleJobRunAsync(db, job, run, history, template, upscaleClipId, ct);
            return;
        }

        var existingClip = await db.OutputClips.AsNoTracking()
            .FirstOrDefaultAsync(c => c.JobRunId == run.Id, ct);
        if (existingClip is not null)
        {
            run.State = JobRunState.Succeeded;
            run.FinishedAt ??= timeProvider.GetUtcNow();
            if (job.State != JobState.Completed)
                JobStateMachine.Transition(job, JobState.Completed, timeProvider);
            await db.SaveChangesAsync(ct);
            return;
        }

        var descriptor = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(
            template.DescriptorJson, TemplateJsonOptions.Default)
            ?? throw new InvalidOperationException("Invalid template descriptor JSON.");

        var resolvedWorkflow = JsonNode.Parse(run.ResolvedWorkflowJson)?.AsObject() ?? new JsonObject();
        var outputFile = SelectOutputFile(history, descriptor, resolvedWorkflow)
            ?? throw new InvalidOperationException($"No matching output file found in history for prompt '{run.PromptId}'.");

        var mediaRoot = Path.GetFullPath(storageOptions.Value.MediaRoot);
        var tmpDir = Path.Combine(mediaRoot, "tmp");
        Directory.CreateDirectory(tmpDir);
        var tmpPart = Path.Combine(tmpDir, $"{Guid.NewGuid():N}.part");

        var clipId = Guid.CreateVersion7();
        var now = timeProvider.GetUtcNow();
        var relClipDir = Path.Combine("clips", now.ToString("yyyy"), now.ToString("MM"), clipId.ToString("N")).Replace('\\', '/');
        var absClipDir = Path.Combine(mediaRoot, relClipDir);

        try
        {
            // 1. Stream /view to .part while hashing
            string sha256;
            long sizeBytes;
            using (var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                await using var viewStream = await comfyClient.ViewAsync(
                    new ComfyViewFile(outputFile.Filename, outputFile.Subfolder, outputFile.Type), ct);
                await using var fs = new FileStream(tmpPart, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, useAsync: true);
                var buf = new byte[64 * 1024];
                int read;
                long total = 0;
                while ((read = await viewStream.ReadAsync(buf, ct)) > 0)
                {
                    hasher.AppendData(buf, 0, read);
                    await fs.WriteAsync(buf.AsMemory(0, read), ct);
                    total += read;
                }
                sizeBytes = total;
                sha256 = Convert.ToHexStringLower(hasher.GetHashAndReset());
            }

            if (sizeBytes == 0)
                throw new InvalidOperationException("Downloaded clip file is empty.");

            // 2. Probe with ffprobe & classify media type
            var (mediaType, mimeType, defaultExt) = DetectMediaInfo(outputFile.Filename);
            var probe = await mediaTool.ProbeAsync(tmpPart, ct);
            if (mediaType != MediaType.Audio && (probe.Width <= 0 || probe.Height <= 0))
                throw new InvalidOperationException("Downloaded file has no valid visual stream.");

            Directory.CreateDirectory(absClipDir);

            // 3. Extract poster
            var relPosterPath = $"{relClipDir}/poster.jpg";
            var absPosterPath = Path.Combine(absClipDir, "poster.jpg");
            if (mediaType == MediaType.Image)
            {
                await mediaTool.ExtractImageThumbAsync(tmpPart, absPosterPath, ct);
            }
            else
            {
                var midSec = probe.DurationMs > 0 ? probe.DurationMs / 2000.0 : 0.0;
                await mediaTool.ExtractPosterAsync(tmpPart, midSec, absPosterPath, ct);
            }

            // 4. Write sidecars
            await File.WriteAllTextAsync(Path.Combine(absClipDir, "probe.json"), probe.RawJson, ct);
            await File.WriteAllTextAsync(Path.Combine(absClipDir, "workflow.frozen.json"), run.ResolvedWorkflowJson, ct);

            var paramsObj = JsonNode.Parse(job.ParamsJson)?.AsObject();
            var promptText = paramsObj?["prompt"]?.GetValue<string>() ?? "";
            long? seedVal = null;
            if (paramsObj?["seed"] is JsonValue sv && sv.TryGetValue<long>(out var sl))
                seedVal = sl;

            var provenance = JsonSerializer.Serialize(new
            {
                clipId,
                jobId = job.Id,
                jobRunId = run.Id,
                promptId = run.PromptId,
                templateKey = template.Key,
                templateVersion = template.Version,
                paramsJson = paramsObj,
                sourceFile = outputFile.Filename,
                sha256,
                sizeBytes,
                probe.Width,
                probe.Height,
                probe.DurationMs,
                probe.Fps,
                probe.VideoCodec,
                probe.HasAudio,
                probe.AudioCodec,
                probe.AudioChannels,
                ingestedAt = now
            }, new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(Path.Combine(absClipDir, "provenance.json"), provenance, ct);

            // 5. Move clip into place atomically
            var ext = Path.GetExtension(outputFile.Filename);
            if (string.IsNullOrEmpty(ext)) ext = defaultExt;
            var relVideoPath = $"{relClipDir}/clip{ext}";
            var absVideoPath = Path.Combine(absClipDir, $"clip{ext}");
            File.Move(tmpPart, absVideoPath, overwrite: true);

            // 6. Commit OutputClip + Job.Completed in a single transaction
            var isSmokeTest = job.Label?.StartsWith("Smoke Test ·", StringComparison.Ordinal) == true;
            var clip = new OutputClip
            {
                Id = clipId,
                JobRunId = run.Id,
                JobId = job.Id,
                ProjectId = job.ProjectId,
                Status = isSmokeTest ? ClipStatus.Archived : ClipStatus.Inbox,
                StatusChangedAt = now,
                StoragePath = relVideoPath,
                PosterPath = relPosterPath,
                MediaType = mediaType,
                MimeType = mimeType,
                Sha256 = sha256,
                SizeBytes = sizeBytes,
                DurationMs = mediaType == MediaType.Image ? 0 : probe.DurationMs,
                Width = probe.Width,
                Height = probe.Height,
                Fps = probe.Fps,
                VideoCodec = probe.VideoCodec,
                HasAudio = probe.HasAudio,
                AudioCodec = probe.AudioCodec,
                AudioChannels = probe.AudioChannels,
                ProbeJson = probe.RawJson,
                Prompt = promptText,
                Seed = seedVal,
                TemplateKey = template.Key,
                TemplateVersion = template.Version,
                SourceFile = outputFile.Filename,
                ParentClipId = job.ParentClipId,
                MaterialKitId = job.MaterialKitId,
                ShotArchetype = job.ShotArchetype,
                VisualCueSummary = job.VisualCueSummary,
                PresetKeysJson = job.PresetKeysJson,
                CameraMetaJson = job.CameraMetaJson,
                SceneBoardId = job.SceneBoardId,
                LookbookSubjectId = job.LookbookSubjectId,
                LookbookSubjectIdsJson = job.LookbookSubjectIdsJson,
                ShotCode = job.ShotCode,
                IngestedAt = now
            };

            db.OutputClips.Add(clip);
            if (isSmokeTest)
            {
                var smokeTag = await db.Tags.FirstOrDefaultAsync(t => t.Name == "smoke-test", ct);
                if (smokeTag is null)
                {
                    smokeTag = new Tag { Id = Guid.CreateVersion7(), Name = "smoke-test" };
                    db.Tags.Add(smokeTag);
                }
                db.ClipTags.Add(new ClipTag { ClipId = clip.Id, TagId = smokeTag.Id });
            }
            run.State = JobRunState.Succeeded;
            run.FinishedAt ??= now;
            if (run.StartedAt.HasValue && run.ExecMs is null)
                run.ExecMs = (long)(run.FinishedAt.Value - run.StartedAt.Value).TotalMilliseconds;
            run.HistoryJson = history.RawJson.ToJsonString();

            JobStateMachine.Transition(job, JobState.Completed, timeProvider);
            await db.SaveChangesAsync(ct);

            await eventBus.PublishClipReadyAsync(new ClipReadyEvent(
                eventBus.NextSeq(),
                clip.Id,
                job.Id,
                $"/api/clips/{clip.Id}/poster",
                clip.SceneBoardId,
                clip.ShotCode,
                clip.MediaType.ToString()), ct);

            await eventBus.PublishJobChangedAsync(new JobChangedEvent(
                eventBus.NextSeq(),
                job.Id,
                job.BatchId,
                job.State.ToString(),
                job.AttemptCount,
                null,
                null,
                job.QueueOrder,
                job.SceneBoardId,
                job.ShotCode,
                job.Label), ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Ingest failed for job {JobId} run {RunId}", job.Id, run.Id);
            if (Directory.Exists(absClipDir))
            {
                try { Directory.Delete(absClipDir, recursive: true); } catch { /* ignore */ }
            }
            throw;
        }
        finally
        {
            try { if (File.Exists(tmpPart)) File.Delete(tmpPart); } catch { /* ignore */ }
        }
    }

    private async Task IngestUpscaleJobRunAsync(
        StudioDbContext db,
        Job job,
        JobRun run,
        HistoryEntryDto history,
        WorkflowTemplate template,
        Guid targetClipId,
        CancellationToken ct)
    {
        var targetClip = await db.OutputClips.FirstOrDefaultAsync(c => c.Id == targetClipId && c.DeletedAt == null, ct)
            ?? throw new InvalidOperationException($"Target clip {targetClipId} for upscale was not found.");

        var descriptor = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(
            template.DescriptorJson, TemplateJsonOptions.Default)
            ?? throw new InvalidOperationException("Invalid template descriptor JSON.");

        var resolvedWorkflow = JsonNode.Parse(run.ResolvedWorkflowJson)?.AsObject() ?? new JsonObject();
        var outputFile = SelectOutputFile(history, descriptor, resolvedWorkflow)
            ?? throw new InvalidOperationException($"No matching output file found in history for upscale prompt '{run.PromptId}'.");

        var mediaRoot = Path.GetFullPath(storageOptions.Value.MediaRoot);
        var tmpDir = Path.Combine(mediaRoot, "tmp");
        Directory.CreateDirectory(tmpDir);
        var tmpPart = Path.Combine(tmpDir, $"{Guid.NewGuid():N}.part");

        var relUpscaledPath = $"upscaled/{targetClipId:N}.mp4";
        var absUpscaledPath = Path.Combine(mediaRoot, relUpscaledPath);
        Directory.CreateDirectory(Path.GetDirectoryName(absUpscaledPath)!);

        try
        {
            await using (var viewStream = await comfyClient.ViewAsync(
                new ComfyViewFile(outputFile.Filename, outputFile.Subfolder, outputFile.Type), ct))
            await using (var fs = new FileStream(tmpPart, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024, useAsync: true))
            {
                await viewStream.CopyToAsync(fs, ct);
            }

            if (new FileInfo(tmpPart).Length == 0)
                throw new InvalidOperationException("Downloaded upscaled clip file is empty.");

            var probe = await mediaTool.ProbeAsync(tmpPart, ct);
            if (probe.Width <= 0 || probe.Height <= 0)
                throw new InvalidOperationException("Upscaled file has no valid video stream.");

            File.Move(tmpPart, absUpscaledPath, overwrite: true);

            var now = timeProvider.GetUtcNow();
            targetClip.UpscaledFilePath = relUpscaledPath;
            targetClip.UpscaledWidth = probe.Width;
            targetClip.UpscaledHeight = probe.Height;
            targetClip.UpscaleStatus = ClipUpscaleStatus.Ready;
            targetClip.UpscaleJobId = job.Id;

            run.State = JobRunState.Succeeded;
            run.FinishedAt ??= now;
            if (run.StartedAt.HasValue && run.ExecMs is null)
                run.ExecMs = (long)(run.FinishedAt.Value - run.StartedAt.Value).TotalMilliseconds;
            run.HistoryJson = history.RawJson.ToJsonString();

            JobStateMachine.Transition(job, JobState.Completed, timeProvider);
            await db.SaveChangesAsync(ct);

            await eventBus.PublishClipUpscaledAsync(new ClipUpscaledEvent(
                eventBus.NextSeq(),
                targetClip.Id,
                targetClip.UpscaleStatus.ToString(),
                targetClip.UpscaledWidth,
                targetClip.UpscaledHeight,
                null), ct);

            await eventBus.PublishJobChangedAsync(new JobChangedEvent(
                eventBus.NextSeq(),
                job.Id,
                job.BatchId,
                job.State.ToString(),
                job.AttemptCount,
                null,
                null,
                job.QueueOrder), ct);
        }
        finally
        {
            try { if (File.Exists(tmpPart)) File.Delete(tmpPart); } catch { /* ignore */ }
        }
    }

    internal static HistoryOutputFileDto? SelectOutputFile(
        HistoryEntryDto history,
        WorkflowTemplateDescriptor descriptor,
        JsonObject resolvedWorkflow)
    {
        var primaryOut = descriptor.Outputs.FirstOrDefault(o => o.Primary) ?? descriptor.Outputs.FirstOrDefault();
        if (primaryOut is null) return null;

        var keys = primaryOut.HistoryKeys is { Count: > 0 }
            ? primaryOut.HistoryKeys
            : ["videos", "images", "gifs", "audio"];
        var exts = primaryOut.Extensions is { Count: > 0 }
            ? primaryOut.Extensions.Select(e => e.ToLowerInvariant()).ToHashSet()
            : null;

        var matchingNodeIds = new List<string>();
        foreach (var nodeId in history.Outputs.Keys)
        {
            if (primaryOut.Node is null)
            {
                matchingNodeIds.Add(nodeId);
                continue;
            }
            if (!string.IsNullOrEmpty(primaryOut.Node.Id) && nodeId != primaryOut.Node.Id)
                continue;
            if (!string.IsNullOrEmpty(primaryOut.Node.ClassType))
            {
                var ct = resolvedWorkflow[nodeId]?["class_type"]?.GetValue<string>();
                if (!string.Equals(ct, primaryOut.Node.ClassType, StringComparison.Ordinal))
                    continue;
            }
            if (!string.IsNullOrEmpty(primaryOut.Node.Title))
            {
                var title = resolvedWorkflow[nodeId]?["_meta"]?["title"]?.GetValue<string>();
                if (!string.Equals(title, primaryOut.Node.Title, StringComparison.Ordinal))
                    continue;
            }
            matchingNodeIds.Add(nodeId);
        }

        var candidates = new List<HistoryOutputFileDto>();
        foreach (var nId in matchingNodeIds)
        {
            var nodeOut = history.Outputs[nId];
            foreach (var k in keys)
            {
                if (!nodeOut.MediaByKey.TryGetValue(k, out var files)) continue;
                foreach (var f in files)
                {
                    if (exts is not null && !exts.Contains(Path.GetExtension(f.Filename).ToLowerInvariant()))
                        continue;
                    candidates.Add(f);
                }
            }
        }

        if (candidates.Count == 0) return null;
        return primaryOut.Pick.Equals("first", StringComparison.OrdinalIgnoreCase)
            ? candidates[0]
            : candidates[^1];
    }

    public static (MediaType MediaType, string MimeType, string DefaultExt) DetectMediaInfo(string filename)
    {
        var ext = Path.GetExtension(filename).ToLowerInvariant();
        return ext switch
        {
            ".png" => (MediaType.Image, "image/png", ".png"),
            ".jpg" or ".jpeg" => (MediaType.Image, "image/jpeg", ".jpg"),
            ".webp" => (MediaType.Image, "image/webp", ".webp"),
            ".gif" => (MediaType.Image, "image/gif", ".gif"),
            ".webm" => (MediaType.Video, "video/webm", ".webm"),
            ".mov" => (MediaType.Video, "video/quicktime", ".mov"),
            ".mkv" => (MediaType.Video, "video/x-matroska", ".mkv"),
            ".mp3" => (MediaType.Audio, "audio/mpeg", ".mp3"),
            ".wav" => (MediaType.Audio, "audio/wav", ".wav"),
            _ => (MediaType.Video, "video/mp4", ".mp4")
        };
    }
}
