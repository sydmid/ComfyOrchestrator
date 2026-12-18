using System.Text.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Application.Abstractions.Events;
using ComfyOrchestrator.Application.Abstractions.Persistence;
using ComfyOrchestrator.Application.Abstractions.Queue;
using ComfyOrchestrator.Application.Common;
using ComfyOrchestrator.Application.Features.Templates;
using ComfyOrchestrator.Application.Options;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using ComfyOrchestrator.Domain.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Application.Features.Batches;

public sealed class BatchService(
    IStudioDbContext db,
    IQueueWakeupSignal wakeup,
    IStudioEventBus bus,
    IOptions<QueueOptions> queueOpts,
    TimeProvider timeProvider)
{
    public async Task<Result<BatchPreviewResponse>> PreviewAsync(BatchMatrixRequest req, CancellationToken ct = default)
    {
        var tpl = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.TemplateId, ct);
        if (tpl is null) return Result<BatchPreviewResponse>.NotFound("Template not found.");

        var maxBatch = queueOpts.Value.MaxBatchSize;
        var totalCount = BatchMatrixExpander.ComputeTotalCount(req);
        var warnings = new List<string>();
        if (totalCount > maxBatch)
            warnings.Add($"Batch expands to {totalCount} jobs, exceeding cap {maxBatch}.");

        var specs = BatchMatrixExpander.Expand(req, Math.Min(50, maxBatch));
        return Result<BatchPreviewResponse>.Ok(new BatchPreviewResponse(
            totalCount,
            maxBatch,
            specs.Select(s => new BatchPreviewJobDto(s.Label, s.Params, s.Assets)).ToList(),
            warnings));
    }

    public async Task<Result<CreateBatchResponse>> CreateAsync(BatchMatrixRequest req, CancellationToken ct = default)
    {
        var tpl = await db.WorkflowTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == req.TemplateId, ct);
        if (tpl is null) return Result<CreateBatchResponse>.NotFound("Template not found.");

        var totalCount = BatchMatrixExpander.ComputeTotalCount(req);
        if (totalCount > queueOpts.Value.MaxBatchSize)
            return Result<CreateBatchResponse>.Validation($"Batch count {totalCount} exceeds MaxBatchSize ({queueOpts.Value.MaxBatchSize}).");

        var specs = BatchMatrixExpander.Expand(req, queueOpts.Value.MaxBatchSize);
        if (specs.Count == 0)
            return Result<CreateBatchResponse>.Validation("Batch expanded to 0 jobs.");

        var allAssetIds = specs.SelectMany(s => s.Assets.Values.SelectMany(v => v)).Distinct().ToList();
        if (allAssetIds.Count > 0)
        {
            var foundIds = await db.Assets.AsNoTracking()
                .Where(a => allAssetIds.Contains(a.Id) && a.DeletedAt == null)
                .Select(a => a.Id)
                .ToListAsync(ct);
            var missing = allAssetIds.Except(foundIds).ToList();
            if (missing.Count > 0)
                return Result<CreateBatchResponse>.Validation($"Missing asset IDs: {string.Join(", ", missing)}");
        }

        var desc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(tpl.DescriptorJson, TemplateJsonOptions.Default)!;
        var wfJson = JsonNode.Parse(tpl.WorkflowJson)!.AsObject();
        try
        {
            var sampleMedia = specs[0].Assets.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<string>)kv.Value.Select(id => $"{id:N}.png").ToList());
            TemplateBinder.Bind(wfJson, desc, specs[0].Params, sampleMedia);
        }
        catch (TemplateBindException ex)
        {
            return Result<CreateBatchResponse>.Validation(ex.Message);
        }

        var projectId = req.ProjectId ?? StudioDefaults.DefaultProjectId;
        var now = timeProvider.GetUtcNow();
        var batchId = Guid.CreateVersion7();

        var batch = new Batch
        {
            Id = batchId,
            ProjectId = projectId,
            Name = string.IsNullOrWhiteSpace(req.Name) ? $"{tpl.DisplayName} ({specs.Count})" : req.Name,
            TemplateId = tpl.Id,
            MatrixJson = JsonSerializer.Serialize(req),
            JobCount = specs.Count,
            CreatedAt = now
        };
        db.Batches.Add(batch);

        var maxOrder = await db.Jobs.MaxAsync(j => (long?)j.QueueOrder, ct) ?? 0L;
        var createdJobs = new List<Job>(specs.Count);
        var presetKeysJson = req.PresetKeys is { Count: > 0 } ? JsonSerializer.Serialize(req.PresetKeys) : null;
        var cameraMetaJson = string.IsNullOrWhiteSpace(req.CameraMetaJson) ? null : req.CameraMetaJson;

        foreach (var spec in specs)
        {
            maxOrder += 1024L;
            var job = new Job
            {
                Id = Guid.CreateVersion7(),
                ProjectId = projectId,
                BatchId = batchId,
                TemplateId = tpl.Id,
                ParamsJson = JsonSerializer.Serialize(spec.Params),
                Label = spec.Label,
                State = JobState.Pending,
                QueueOrder = maxOrder,
                MaxAttempts = queueOpts.Value.MaxAttempts,
                PresetKeysJson = presetKeysJson,
                CameraMetaJson = cameraMetaJson,
                CreatedAt = now,
                UpdatedAt = now
            };
            foreach (var (role, ids) in spec.Assets)
            {
                for (var i = 0; i < ids.Count; i++)
                {
                    job.Assets.Add(new JobAsset { JobId = job.Id, Role = role, Ordinal = i, AssetId = ids[i] });
                }
            }
            createdJobs.Add(job);
        }

        db.Jobs.AddRange(createdJobs);
        await db.SaveChangesAsync(ct);

        wakeup.Wake();
        var pendingTotal = await db.Jobs.CountAsync(j => j.State == JobState.Pending, ct);
        var activeTotal = await db.Jobs.CountAsync(j => j.State == JobState.PreparingAssets || j.State == JobState.Submitted || j.State == JobState.Running || j.State == JobState.Ingesting, ct);
        var failedTotal = await db.Jobs.CountAsync(j => j.State == JobState.Failed, ct);
        await bus.PublishQueueStateAsync(new QueueStateEvent(bus.NextSeq(), false, null, pendingTotal, activeTotal, failedTotal), ct);

        return Result<CreateBatchResponse>.Ok(new CreateBatchResponse(
            batch.Id,
            batch.Name,
            batch.JobCount,
            batch.CreatedAt,
            createdJobs.Select(j => j.Id).ToList()));
    }

    public async Task<Result<BatchDetailResponse>> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var batch = await db.Batches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
        if (batch is null) return Result<BatchDetailResponse>.NotFound("");

        var counts = await db.Jobs
            .Where(j => j.BatchId == id)
            .GroupBy(j => j.State)
            .Select(g => new { state = g.Key.ToString(), count = g.Count() })
            .ToDictionaryAsync(x => x.state, x => x.count, ct);

        return Result<BatchDetailResponse>.Ok(new BatchDetailResponse(
            batch.Id,
            batch.Name,
            batch.ProjectId,
            batch.TemplateId,
            batch.JobCount,
            batch.CreatedAt,
            counts));
    }

    public async Task<CancelBatchResponse> CancelAsync(Guid id, CancellationToken ct = default)
    {
        var jobs = await db.Jobs
            .Where(j => j.BatchId == id && j.State != JobState.Completed && j.State != JobState.Cancelled && j.State != JobState.Failed)
            .ToListAsync(ct);
        var cancelled = 0;
        foreach (var j in jobs)
        {
            if (j.State == JobState.Pending)
            {
                JobStateMachine.Transition(j, JobState.Cancelled, timeProvider);
                cancelled++;
            }
            else
            {
                j.CancelRequested = true;
            }
        }
        await db.SaveChangesAsync(ct);
        return new CancelBatchResponse(cancelled, jobs.Count);
    }
}
