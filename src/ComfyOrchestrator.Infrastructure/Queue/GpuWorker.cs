using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using ComfyOrchestrator.Application.Abstractions.Events;
using ComfyOrchestrator.Application.Abstractions.Storage;
using ComfyOrchestrator.Application.Features.Jobs;
using ComfyOrchestrator.Application.Features.Templates;
using ComfyOrchestrator.Application.Options;
using ComfyOrchestrator.Comfy;
using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;
using ComfyOrchestrator.Domain.Services;
using ComfyOrchestrator.Infrastructure.Persistence;
using ComfyOrchestrator.Infrastructure.Server;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ComfyOrchestrator.Infrastructure.Queue;

public sealed class GpuWorker(
    IServiceScopeFactory scopeFactory,
    IComfyUiClient comfyClient,
    ServerStatusMonitor statusMonitor,
    QueueWakeupSignal wakeup,
    IStudioEventBus eventBus,
    IOptionsMonitor<ComfyUiOptions> comfyOptions,
    IOptionsMonitor<QueueOptions> queueOptions,
    IOptions<StorageOptions> storageOptions,
    IOptions<DatabaseOptions> databaseOptions,
    IBlobStorage blobStorage,
    TimeProvider timeProvider,
    ILogger<GpuWorker> logger) : BackgroundService
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<ComfyEvent>> _terminalEvents = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (Guid JobId, Guid RunId, DateTimeOffset StartedAt, DateTimeOffset LastProgress, Guid? SceneBoardId, string? ShotCode)> _activeTracking = new(StringComparer.Ordinal);
    private string _clientId = "";
    private int _consecutiveFailures;
    private bool _wasPaused;
    private DateTimeOffset _lastBusyAt;
    private bool _idleFreeCalled;
    private DateTimeOffset _lastBackupDate;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _lastBusyAt = timeProvider.GetUtcNow();

        using (var scope = scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            var setting = await db.Settings.FindAsync(["comfy.clientId"], stoppingToken);
            _clientId = setting?.Value ?? Guid.NewGuid().ToString("N");
        }

        // Start persistent WS listener loop in background
        var wsTask = RunWsListenerAsync(stoppingToken);

        // Wait briefly for initial heartbeat
        await Task.Delay(TimeSpan.FromMilliseconds(200), timeProvider, stoppingToken);
        await ReconcileNonTerminalJobsAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await MaybeRunNightlyBackupAsync(stoppingToken);

                var status = statusMonitor.Current.State;
                if (status is ServerConnectionState.Connected or ServerConnectionState.Degraded)
                {
                    var processed = await TryProcessNextJobAsync(stoppingToken);
                    if (processed)
                    {
                        _lastBusyAt = timeProvider.GetUtcNow();
                        _idleFreeCalled = false;
                        continue; // Immediately check for next job so GPU never idles
                    }

                    await MaybeFreeOnIdleAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unhandled error in GpuWorker loop");
            }

            var idleWake = TimeSpan.FromMilliseconds(Math.Max(100, queueOptions.CurrentValue.IdleWakeMs));
            await wakeup.WaitAsync(idleWake, stoppingToken);
        }

        try { await wsTask; } catch (OperationCanceledException) { }
    }

    private async Task RunWsListenerAsync(CancellationToken ct)
    {
        var minMs = Math.Max(100, comfyOptions.CurrentValue.WsBackoffMinMs);
        var maxMs = Math.Max(minMs, comfyOptions.CurrentValue.WsBackoffMaxMs);
        var delayMs = minMs;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await foreach (var ev in comfyClient.ConnectEventsAsync(_clientId, ct))
                {
                    delayMs = minMs; // Reset backoff on successful message
                    await HandleComfyEventAsync(ev, ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "ComfyUI WS disconnected; reconnecting in {DelayMs}ms", delayMs);
            }

            var jitter = Random.Shared.Next(0, Math.Max(50, delayMs / 4));
            try
            {
                await Task.Delay(TimeSpan.FromMilliseconds(delayMs + jitter), timeProvider, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            delayMs = Math.Min(maxMs, delayMs * 2);
        }
    }

    private async Task HandleComfyEventAsync(ComfyEvent ev, CancellationToken ct)
    {
        switch (ev)
        {
            case ComfyExecutionStartEvent start:
                if (_activeTracking.TryGetValue(start.PromptId, out var startTrack))
                {
                    await TransitionToRunningIfSubmittedAsync(startTrack.JobId, startTrack.RunId, ct);
                }
                break;

            case ComfyProgressEvent prog:
                if (_activeTracking.TryGetValue(prog.PromptId, out var progTrack))
                {
                    await TransitionToRunningIfSubmittedAsync(progTrack.JobId, progTrack.RunId, ct);
                    var now = timeProvider.GetUtcNow();
                    var throttle = TimeSpan.FromMilliseconds(Math.Max(50, queueOptions.CurrentValue.ProgressThrottleMs));
                    if (now - progTrack.LastProgress >= throttle || prog.Value >= prog.Max)
                    {
                        var startedAt = progTrack.StartedAt == DateTimeOffset.MinValue ? now : progTrack.StartedAt;
                        _activeTracking[prog.PromptId] = (progTrack.JobId, progTrack.RunId, startedAt, now, progTrack.SceneBoardId, progTrack.ShotCode);
                        var pct = prog.Max > 0 ? Math.Round(prog.Value * 100.0 / prog.Max, 1) : 0;
                        double? etaSec = null;
                        if (prog.Value > 0 && prog.Max > prog.Value && now > startedAt)
                        {
                            var elapsedSec = (now - startedAt).TotalSeconds;
                            if (elapsedSec > 0.2)
                                etaSec = Math.Round(elapsedSec * (prog.Max - prog.Value) / prog.Value, 1);
                        }
                        await eventBus.PublishJobProgressAsync(new JobProgressEvent(
                            eventBus.NextSeq(),
                            progTrack.JobId,
                            progTrack.RunId,
                            prog.NodeId,
                            prog.Value,
                            prog.Max,
                            pct,
                            etaSec,
                            progTrack.SceneBoardId,
                            progTrack.ShotCode), ct);
                    }
                }
                break;

            case ComfyExecutionSuccessEvent ok:
                if (_terminalEvents.TryGetValue(ok.PromptId, out var okTcs))
                    okTcs.TrySetResult(ok);
                break;

            case ComfyExecutionErrorEvent err:
                if (_terminalEvents.TryGetValue(err.PromptId, out var errTcs))
                    errTcs.TrySetResult(err);
                break;

            case ComfyExecutionInterruptedEvent intr:
                if (_terminalEvents.TryGetValue(intr.PromptId, out var intrTcs))
                    intrTcs.TrySetResult(intr);
                break;
        }
    }

    private async Task TransitionToRunningIfSubmittedAsync(Guid jobId, Guid runId, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        var job = await db.Jobs.FirstOrDefaultAsync(j => j.Id == jobId, ct);
        var run = await db.JobRuns.FirstOrDefaultAsync(r => r.Id == runId, ct);
        if (job is null || run is null || job.State != JobState.Submitted) return;

        var now = timeProvider.GetUtcNow();
        run.State = JobRunState.Running;
        run.StartedAt ??= now;
        if (run.SubmittedAt.HasValue && run.QueueWaitMs is null)
            run.QueueWaitMs = (long)(run.StartedAt.Value - run.SubmittedAt.Value).TotalMilliseconds;
        JobStateMachine.Transition(job, JobState.Running, timeProvider);
        await db.SaveChangesAsync(ct);
        await PublishJobChangedAsync(job, ct);
    }

    private async Task ReconcileNonTerminalJobsAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        var ingest = scope.ServiceProvider.GetRequiredService<IngestPipeline>();

        var stuck = await db.Jobs
            .Include(j => j.Runs)
            .Include(j => j.Template)
            .Where(j => j.State == JobState.PreparingAssets ||
                        j.State == JobState.Submitted ||
                        j.State == JobState.Running ||
                        j.State == JobState.Ingesting)
            .OrderBy(j => j.QueueOrder)
            .ToListAsync(ct);

        if (stuck.Count == 0) return;

        QueueStateDto? queueState = null;
        try { queueState = await comfyClient.GetQueueAsync(ct); } catch { /* server may be offline */ }

        foreach (var job in stuck)
        {
            var latestRun = job.Runs.OrderByDescending(r => r.AttemptNo).FirstOrDefault();
            try
            {
                if (job.State == JobState.PreparingAssets || latestRun is null)
                {
                    if (latestRun is not null && latestRun.State == JobRunState.Preparing)
                        latestRun.State = JobRunState.Lost;
                    RequeueOrFailLost(job, "Interrupted during PreparingAssets");
                    await db.SaveChangesAsync(ct);
                    await PublishJobChangedAsync(job, ct);
                    continue;
                }

                HistoryEntryDto? hist = null;
                try { hist = await comfyClient.GetHistoryAsync(latestRun.PromptId, ct); } catch { /* ignore */ }

                if (hist is not null && hist.Completed)
                {
                    if (job.State != JobState.Ingesting)
                        JobStateMachine.Transition(job, JobState.Ingesting, timeProvider);
                    await db.SaveChangesAsync(ct);
                    await ingest.IngestJobRunAsync(db, job, latestRun, hist, job.Template!, ct);
                    continue;
                }

                if (hist is not null && hist.StatusStr == "error")
                {
                    await HandleExecutionFailureAsync(db, job, latestRun, hist.ErrorMessage ?? "Execution error", hist.ErrorType, hist.Traceback, ct);
                    continue;
                }

                if (job.State == JobState.Ingesting)
                {
                    // No history entry found; mark run lost and requeue
                    latestRun.State = JobRunState.Lost;
                    RequeueOrFailLost(job, "Missing history during Ingesting recovery");
                    await db.SaveChangesAsync(ct);
                    await PublishJobChangedAsync(job, ct);
                    continue;
                }

                // Check if still in ComfyUI queue
                var inComfyQueue = queueState is not null &&
                    (queueState.Running.Any(x => x.PromptId == latestRun.PromptId) ||
                     queueState.Pending.Any(x => x.PromptId == latestRun.PromptId));

                if (inComfyQueue)
                {
                    // Track and wait for completion
                    await TrackAndCompleteAsync(db, ingest, job, latestRun, job.Template!, ct);
                }
                else
                {
                    latestRun.State = JobRunState.Lost;
                    RequeueOrFailLost(job, "Prompt not found in ComfyUI queue or history on recovery");
                    await db.SaveChangesAsync(ct);
                    await PublishJobChangedAsync(job, ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error reconciling job {JobId} on startup", job.Id);
                if (latestRun is not null && latestRun.State is not (JobRunState.Succeeded or JobRunState.Failed or JobRunState.Lost))
                {
                    latestRun.State = JobRunState.Failed;
                    latestRun.FinishedAt = timeProvider.GetUtcNow();
                    latestRun.ErrorMessage = ex.Message;
                }
                if (job.State is not (JobState.Completed or JobState.Failed or JobState.Cancelled))
                {
                    JobStateMachine.Transition(job, JobState.Failed, timeProvider, FailureKind.Unknown, ex.Message);
                    await db.SaveChangesAsync(ct);
                    await RecordFailureAndMaybePauseAsync(db, job, ct);
                }
            }
        }
    }

    private async Task<bool> TryProcessNextJobAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
        var assetService = scope.ServiceProvider.GetRequiredService<IAssetRemoteSyncService>();
        var ingest = scope.ServiceProvider.GetRequiredService<IngestPipeline>();

        if (wakeup.ConsumeFailureCounterReset())
        {
            Interlocked.Exchange(ref _consecutiveFailures, 0);
            _wasPaused = false;
        }

        var pausedSetting = await db.Settings.FindAsync(["queue.paused"], ct);
        if (string.Equals(pausedSetting?.Value, "true", StringComparison.OrdinalIgnoreCase))
        {
            _wasPaused = true;
            return false;
        }

        if (_wasPaused)
        {
            _wasPaused = false;
            Interlocked.Exchange(ref _consecutiveFailures, 0);
        }

        // Enforce single active job on GPU and atomically claim on Postgres
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? claimTx = null;
        Job? job;
        if (db.Database.IsNpgsql())
        {
            claimTx = await db.Database.BeginTransactionAsync(ct);
            var hasActive = await db.Jobs.AnyAsync(j =>
                j.State == JobState.PreparingAssets ||
                j.State == JobState.Submitted ||
                j.State == JobState.Running, ct);
            if (hasActive)
            {
                await claimTx.DisposeAsync();
                return false;
            }

            var nextJobId = await db.Database
                .SqlQueryRaw<Guid>("""SELECT "Id" AS "Value" FROM "Jobs" WHERE "State" = 'Pending' ORDER BY "QueueOrder" ASC LIMIT 1 FOR UPDATE SKIP LOCKED""")
                .FirstOrDefaultAsync(ct);

            if (nextJobId == Guid.Empty)
            {
                await claimTx.DisposeAsync();
                return false;
            }

            job = await db.Jobs
                .Include(j => j.Template)
                .Include(j => j.Assets).ThenInclude(ja => ja.Asset)
                .FirstOrDefaultAsync(j => j.Id == nextJobId, ct);

            if (job is null)
            {
                await claimTx.DisposeAsync();
                return false;
            }
        }
        else
        {
            var hasActive = await db.Jobs.AnyAsync(j =>
                j.State == JobState.PreparingAssets ||
                j.State == JobState.Submitted ||
                j.State == JobState.Running, ct);
            if (hasActive) return false;

            job = await db.Jobs
                .Include(j => j.Template)
                .Include(j => j.Assets).ThenInclude(ja => ja.Asset)
                .Where(j => j.State == JobState.Pending)
                .OrderBy(j => j.QueueOrder)
                .FirstOrDefaultAsync(ct);

            if (job is null) return false;
        }

        if (job.CancelRequested)
        {
            JobStateMachine.Transition(job, JobState.Cancelled, timeProvider);
            await db.SaveChangesAsync(ct);
            if (claimTx is not null)
            {
                await claimTx.CommitAsync(ct);
                await claimTx.DisposeAsync();
            }
            await PublishJobChangedAsync(job, ct);
            return true;
        }

        // Claim job -> PreparingAssets
        job.AttemptCount++;
        JobStateMachine.Transition(job, JobState.PreparingAssets, timeProvider);
        var runId = Guid.CreateVersion7();
        var provisionalPromptId = Guid.NewGuid().ToString("N");
        var run = new JobRun
        {
            Id = runId,
            JobId = job.Id,
            AttemptNo = job.AttemptCount,
            ServerKey = ServerKeyHelper.ComputeServerKey(comfyOptions.CurrentValue.BaseUrl),
            ClientId = _clientId,
            PromptId = provisionalPromptId,
            State = JobRunState.Preparing,
            ResolvedWorkflowJson = "{}"
        };
        db.JobRuns.Add(run);
        await db.SaveChangesAsync(ct);
        if (claimTx is not null)
        {
            await claimTx.CommitAsync(ct);
            await claimTx.DisposeAsync();
        }
        await PublishJobChangedAsync(job, ct);

        try
        {
            // 1. Ensure assets on ComfyUI server
            var mediaRefs = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            foreach (var grp in job.Assets.OrderBy(a => a.Ordinal).GroupBy(a => a.Role))
            {
                var names = new List<string>();
                foreach (var ja in grp)
                {
                    if (ja.Asset is null)
                        throw new InvalidOperationException($"Asset {ja.AssetId} missing.");
                    var remoteName = await assetService.EnsureRemoteCopyAsync(ja.Asset, ct);
                    names.Add(remoteName);
                }
                mediaRefs[grp.Key] = names;
            }

            // 2. Bind workflow template
            var tpl = job.Template ?? throw new InvalidOperationException("Job template missing.");
            var wfJson = JsonNode.Parse(tpl.WorkflowJson)!.AsObject();
            var desc = JsonSerializer.Deserialize<WorkflowTemplateDescriptor>(tpl.DescriptorJson, TemplateJsonOptions.Default)!;
            var paramDict = DeserializeParams(job.ParamsJson);
            var bound = TemplateBinder.Bind(wfJson, desc, paramDict, mediaRefs);

            run.ResolvedWorkflowJson = bound.Workflow.ToJsonString();
            await db.SaveChangesAsync(ct);

            if (job.CancelRequested)
            {
                run.State = JobRunState.Interrupted;
                JobStateMachine.Transition(job, JobState.Cancelled, timeProvider);
                await db.SaveChangesAsync(ct);
                await PublishJobChangedAsync(job, ct);
                return true;
            }

            // 3. Submit to ComfyUI (NEVER blind-retry POST /prompt)
            var extraData = new JsonObject
            {
                ["orchestrator"] = new JsonObject
                {
                    ["jobId"] = job.Id.ToString(),
                    ["jobRunId"] = run.Id.ToString()
                }
            };
            var reqPromptId = comfyOptions.CurrentValue.Capabilities.SupportsClientPromptId
                ? provisionalPromptId
                : null;

            PromptSubmitResult submitResult;
            try
            {
                submitResult = await comfyClient.SubmitPromptAsync(bound.Workflow, _clientId, reqPromptId, extraData, ct);
            }
            catch (ComfyValidationException vex)
            {
                run.State = JobRunState.Failed;
                run.FinishedAt = timeProvider.GetUtcNow();
                run.NodeErrorsJson = vex.NodeErrors?.ToJsonString();
                run.ErrorType = "Validation";
                run.ErrorMessage = vex.Message;
                JobStateMachine.Transition(job, JobState.Failed, timeProvider, FailureKind.Validation, vex.Message);
                await db.SaveChangesAsync(ct);
                await RecordFailureAndMaybePauseAsync(db, job, ct);
                return true;
            }
            catch (Exception submitEx) when (submitEx is not OperationCanceledException)
            {
                // Ambiguous submit error -> reconcile via /queue and /history before ever re-POSTing
                logger.LogWarning(submitEx, "Ambiguous /prompt failure for job {JobId}; reconciling", job.Id);
                var reconciledPromptId = await TryFindSubmittedPromptAsync(provisionalPromptId, run.Id, ct);
                if (reconciledPromptId is null)
                {
                    run.State = JobRunState.Lost;
                    run.ErrorMessage = submitEx.Message;
                    if (job.AttemptCount < job.MaxAttempts)
                    {
                        JobStateMachine.Transition(job, JobState.Pending, timeProvider, FailureKind.Transient, submitEx.Message);
                        await db.SaveChangesAsync(ct);
                        await PublishJobChangedAsync(job, ct);
                        await Task.Delay(TimeSpan.FromMilliseconds(queueOptions.CurrentValue.SubmitRetryDelayMs), timeProvider, ct);
                    }
                    else
                    {
                        JobStateMachine.Transition(job, JobState.Failed, timeProvider, FailureKind.Transient, submitEx.Message);
                        await db.SaveChangesAsync(ct);
                        await RecordFailureAndMaybePauseAsync(db, job, ct);
                    }
                    return true;
                }

                submitResult = new PromptSubmitResult(reconciledPromptId, 0, null);
            }

            run.PromptId = submitResult.PromptId;
            run.State = JobRunState.Submitted;
            run.SubmittedAt = timeProvider.GetUtcNow();
            run.ComfyVersion = statusMonitor.Current.ComfyVersion;
            JobStateMachine.Transition(job, JobState.Submitted, timeProvider);
            await db.SaveChangesAsync(ct);
            await PublishJobChangedAsync(job, ct);

            await TrackAndCompleteAsync(db, ingest, job, run, tpl, ct);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Job {JobId} failed in PreparingAssets", job.Id);
            run.State = JobRunState.Failed;
            run.FinishedAt = timeProvider.GetUtcNow();
            run.ErrorMessage = ex.Message;
            JobStateMachine.Transition(job, JobState.Failed, timeProvider, FailureKind.Unknown, ex.Message);
            await db.SaveChangesAsync(ct);
            await RecordFailureAndMaybePauseAsync(db, job, ct);
            return true;
        }
    }

    private async Task TrackAndCompleteAsync(
        StudioDbContext db,
        IngestPipeline ingest,
        Job job,
        JobRun run,
        WorkflowTemplate tpl,
        CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<ComfyEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        _terminalEvents[run.PromptId] = tcs;
        _activeTracking[run.PromptId] = (job.Id, run.Id, DateTimeOffset.MinValue, DateTimeOffset.MinValue, job.SceneBoardId, job.ShotCode);

        try
        {
            var timeoutSec = Math.Max(5, queueOptions.CurrentValue.JobTimeoutSeconds);
            var deadline = timeProvider.GetUtcNow().AddSeconds(timeoutSec);
            var pollInterval = TimeSpan.FromMilliseconds(Math.Max(100, queueOptions.CurrentValue.PollIntervalMs));

            while (!ct.IsCancellationRequested)
            {
                // Check cancellation request
                await db.Entry(job).ReloadAsync(ct);
                if (job.CancelRequested)
                {
                    await CancelRemoteAsync(job.State, run.PromptId, ct);
                    run.State = JobRunState.Interrupted;
                    run.FinishedAt = timeProvider.GetUtcNow();
                    JobStateMachine.Transition(job, JobState.Cancelled, timeProvider);
                    await db.SaveChangesAsync(ct);
                    await PublishJobChangedAsync(job, ct);
                    return;
                }

                // Wait for WS terminal event or poll interval
                var completedTask = await Task.WhenAny(
                    tcs.Task,
                    Task.Delay(pollInterval, timeProvider, ct));

                if (completedTask == tcs.Task)
                {
                    var ev = await tcs.Task;
                    if (ev is ComfyExecutionErrorEvent errEv)
                    {
                        await HandleExecutionFailureAsync(
                            db, job, run,
                            errEv.ExceptionMessage ?? "Execution error",
                            errEv.ExceptionType,
                            errEv.Traceback,
                            ct);
                        return;
                    }
                    if (ev is ComfyExecutionInterruptedEvent)
                    {
                        run.State = JobRunState.Interrupted;
                        run.FinishedAt = timeProvider.GetUtcNow();
                        JobStateMachine.Transition(job, JobState.Cancelled, timeProvider);
                        await db.SaveChangesAsync(ct);
                        await PublishJobChangedAsync(job, ct);
                        return;
                    }
                    // ExecutionSuccess -> fetch history and ingest
                    var okHist = await comfyClient.GetHistoryAsync(run.PromptId, ct);
                    if (okHist is not null)
                    {
                        await RunIngestAsync(db, ingest, job, run, okHist, tpl, ct);
                        return;
                    }
                }

                // Poll /history/{prompt_id} so WS drops never stall completion
                HistoryEntryDto? hist = null;
                try { hist = await comfyClient.GetHistoryAsync(run.PromptId, ct); } catch { /* transient */ }

                if (hist is not null)
                {
                    if (hist.Completed)
                    {
                        await RunIngestAsync(db, ingest, job, run, hist, tpl, ct);
                        return;
                    }
                    if (hist.StatusStr == "error")
                    {
                        if (hist.ErrorType == "execution_interrupted")
                        {
                            run.State = JobRunState.Interrupted;
                            run.FinishedAt = timeProvider.GetUtcNow();
                            JobStateMachine.Transition(job, JobState.Cancelled, timeProvider);
                            await db.SaveChangesAsync(ct);
                            await PublishJobChangedAsync(job, ct);
                            return;
                        }
                        await HandleExecutionFailureAsync(
                            db, job, run,
                            hist.ErrorMessage ?? "Execution error",
                            hist.ExceptionType ?? hist.ErrorType,
                            hist.Traceback,
                            ct);
                        return;
                    }
                }

                if (timeProvider.GetUtcNow() >= deadline)
                {
                    await CancelRemoteAsync(job.State, run.PromptId, ct);
                    run.State = JobRunState.Failed;
                    run.FinishedAt = timeProvider.GetUtcNow();
                    run.ErrorType = "Timeout";
                    run.ErrorMessage = $"Job timed out after {timeoutSec}s.";
                    JobStateMachine.Transition(job, JobState.Failed, timeProvider, FailureKind.Timeout, run.ErrorMessage);
                    await db.SaveChangesAsync(ct);
                    await RecordFailureAndMaybePauseAsync(db, job, ct);
                    return;
                }
            }
        }
        finally
        {
            _terminalEvents.TryRemove(run.PromptId, out _);
            _activeTracking.TryRemove(run.PromptId, out _);
        }
    }

    private async Task RunIngestAsync(
        StudioDbContext db,
        IngestPipeline ingest,
        Job job,
        JobRun run,
        HistoryEntryDto hist,
        WorkflowTemplate tpl,
        CancellationToken ct)
    {
        JobStateMachine.Transition(job, JobState.Ingesting, timeProvider);
        await db.SaveChangesAsync(ct);
        await PublishJobChangedAsync(job, ct);

        try
        {
            await ingest.IngestJobRunAsync(db, job, run, hist, tpl, ct);
            Interlocked.Exchange(ref _consecutiveFailures, 0);

            if (comfyOptions.CurrentValue.Free.Policy.Equals("AfterEachJob", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    await comfyClient.FreeAsync(true, true, ct);
                    run.FreeCalled = true;
                    await db.SaveChangesAsync(ct);
                }
                catch { /* non-fatal */ }
            }
        }
        catch (Exception ex)
        {
            run.State = JobRunState.Failed;
            run.FinishedAt = timeProvider.GetUtcNow();
            run.ErrorType = "Ingest";
            run.ErrorMessage = ex.Message;
            JobStateMachine.Transition(job, JobState.Failed, timeProvider, FailureKind.Ingest, ex.Message);
            await db.SaveChangesAsync(ct);
            await RecordFailureAndMaybePauseAsync(db, job, ct);
        }
    }

    private async Task HandleExecutionFailureAsync(
        StudioDbContext db,
        Job job,
        JobRun run,
        string message,
        string? excType,
        string? traceback,
        CancellationToken ct)
    {
        var isOom = IsOomError(message, excType);
        run.State = JobRunState.Failed;
        run.FinishedAt = timeProvider.GetUtcNow();
        run.ErrorType = excType ?? (isOom ? "Oom" : "ExecutionError");
        run.ErrorMessage = message;
        run.TracebackTrunc = traceback is { Length: > 4000 } ? traceback[..4000] : traceback;

        if (isOom)
        {
            var policy = comfyOptions.CurrentValue.Free.Policy;
            if (!policy.Equals("Never", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    await comfyClient.FreeAsync(true, true, ct);
                    run.FreeCalled = true;
                }
                catch { /* ignore */ }
            }

            var maxOom = queueOptions.CurrentValue.MaxOomRetries;
            var oomAttemptsSoFar = await db.JobRuns.CountAsync(r => r.JobId == job.Id && r.ErrorType != null && r.ErrorType.Contains("Oom") || r.JobId == job.Id && r.FreeCalled, ct);
            if (oomAttemptsSoFar < maxOom && job.AttemptCount < job.MaxAttempts)
            {
                JobStateMachine.Transition(job, JobState.Pending, timeProvider, FailureKind.Oom, message);
                await db.SaveChangesAsync(ct);
                await eventBus.PublishAlertAsync(new StudioAlertEvent(
                    eventBus.NextSeq(), "warning", "OOM_RETRY",
                    $"Job {job.Id} hit OOM; freed VRAM and re-queued (attempt {job.AttemptCount}/{job.MaxAttempts})."), ct);
                await PublishJobChangedAsync(job, ct);
                return;
            }

            JobStateMachine.Transition(job, JobState.Failed, timeProvider, FailureKind.Oom, message);
            await db.SaveChangesAsync(ct);
            await RecordFailureAndMaybePauseAsync(db, job, ct);
            return;
        }

        JobStateMachine.Transition(job, JobState.Failed, timeProvider, FailureKind.Unknown, message);
        await db.SaveChangesAsync(ct);
        await RecordFailureAndMaybePauseAsync(db, job, ct);
    }

    private async Task RecordFailureAndMaybePauseAsync(StudioDbContext db, Job job, CancellationToken ct)
    {
        await PublishJobChangedAsync(job, ct);

        var fails = Interlocked.Increment(ref _consecutiveFailures);
        var threshold = queueOptions.CurrentValue.AutoPauseAfterConsecutiveFailures;
        if (threshold > 0 && fails >= threshold)
        {
            _wasPaused = true;
            var reason = $"Auto-paused after {fails} consecutive failures (last: {job.FailureKind}: {job.LastError}).";
            var pauseDetails = new QueuePauseDetailsDto(
                FailedJobId: job.Id,
                TemplateId: job.TemplateId,
                TemplateKey: job.Template?.Key,
                SceneBoardId: job.SceneBoardId,
                ShotCode: job.ShotCode,
                FailureKind: job.FailureKind?.ToString(),
                LastError: job.LastError,
                ConsecutiveFailures: fails,
                PausedAtUtc: timeProvider.GetUtcNow());

            await SetSettingAsync(db, "queue.paused", "true", ct);
            await SetSettingAsync(db, "queue.pausedReason", reason, ct);
            await SetSettingAsync(db, "queue.pausedMetaJson", JsonSerializer.Serialize(pauseDetails, WebJson), ct);
            await db.SaveChangesAsync(ct);

            await eventBus.PublishAlertAsync(new StudioAlertEvent(
                eventBus.NextSeq(), "error", "QUEUE_AUTO_PAUSED", reason), ct);

            await PublishQueueStateAsync(db, true, reason, pauseDetails, ct);
        }
    }

    private async Task<string?> TryFindSubmittedPromptAsync(string provisionalPromptId, Guid jobRunId, CancellationToken ct)
    {
        try
        {
            var hist = await comfyClient.GetHistoryAsync(provisionalPromptId, ct);
            if (hist is not null) return provisionalPromptId;

            var q = await comfyClient.GetQueueAsync(ct);
            var targetId = jobRunId.ToString();
            foreach (var item in q.Running.Concat(q.Pending))
            {
                if (item.PromptId == provisionalPromptId) return item.PromptId;
                var foundRunId = item.ExtraData?["orchestrator"]?["jobRunId"]?.GetValue<string>();
                if (string.Equals(foundRunId, targetId, StringComparison.OrdinalIgnoreCase))
                    return item.PromptId;
            }
        }
        catch { /* ignore */ }
        return null;
    }

    private async Task CancelRemoteAsync(JobState state, string promptId, CancellationToken ct)
    {
        try
        {
            if (state == JobState.Submitted)
                await comfyClient.DeleteQueuedAsync([promptId], ct);
            else if (state == JobState.Running)
            {
                if (comfyOptions.CurrentValue.Capabilities.InterruptIsScoped)
                {
                    await comfyClient.InterruptAsync(promptId, ct);
                }
                else
                {
                    var q = await comfyClient.GetQueueAsync(ct);
                    if (q.Running.Any(r => r.PromptId == promptId))
                        await comfyClient.InterruptAsync(null, ct);
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Remote cancel failed for {PromptId}", promptId);
        }
    }

    private void RequeueOrFailLost(Job job, string reason)
    {
        if (job.AttemptCount < job.MaxAttempts)
            JobStateMachine.Transition(job, JobState.Pending, timeProvider, FailureKind.Lost, reason);
        else
            JobStateMachine.Transition(job, JobState.Failed, timeProvider, FailureKind.Lost, reason);
    }

    private async Task MaybeFreeOnIdleAsync(CancellationToken ct)
    {
        var opts = comfyOptions.CurrentValue.Free;
        if (_idleFreeCalled || !opts.Policy.Equals("OnOomAndIdle", StringComparison.OrdinalIgnoreCase))
            return;

        var idleSpan = TimeSpan.FromMinutes(Math.Max(1, opts.IdleMinutes));
        if (timeProvider.GetUtcNow() - _lastBusyAt >= idleSpan)
        {
            try
            {
                await comfyClient.FreeAsync(true, true, ct);
                _idleFreeCalled = true;
                logger.LogInformation("Called POST /free after {Minutes} min idle", opts.IdleMinutes);
            }
            catch { /* ignore */ }
        }
    }

    private async Task MaybeRunNightlyBackupAsync(CancellationToken ct)
    {
        if (!string.Equals(databaseOptions.Value.Provider, "Sqlite", StringComparison.OrdinalIgnoreCase))
            return;

        var today = timeProvider.GetUtcNow().Date;
        if (today <= _lastBackupDate.Date) return;

        try
        {
            var root = Path.GetFullPath(storageOptions.Value.MediaRoot);
            var backupDir = Path.Combine(root, "backups");
            Directory.CreateDirectory(backupDir);
            var backupPath = Path.Combine(backupDir, $"studio-{today:yyyyMMdd}.db");
            if (!File.Exists(backupPath))
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
                var conn = db.Database.GetDbConnection();
                await conn.OpenAsync(ct);
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "VACUUM INTO @path;";
                var p = cmd.CreateParameter();
                p.ParameterName = "@path";
                p.Value = backupPath;
                cmd.Parameters.Add(p);
                await cmd.ExecuteNonQueryAsync(ct);

                var oldBackups = Directory.GetFiles(backupDir, "studio-*.db")
                    .OrderByDescending(f => f)
                    .Skip(7);
                foreach (var old in oldBackups)
                {
                    try { File.Delete(old); } catch { /* ignore */ }
                }
            }
            _lastBackupDate = timeProvider.GetUtcNow();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Nightly SQLite backup failed");
        }
    }

    private async Task PublishJobChangedAsync(Job job, CancellationToken ct)
    {
        if (job.SourceClipIdForUpscale is Guid clipId && job.State is JobState.Running or JobState.Failed or JobState.Cancelled)
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<StudioDbContext>();
            if (job.State == JobState.Cancelled)
            {
                await UpscaleCancellationHelper.ResetCancelledUpscaleAsync(
                    db, eventBus, blobStorage, clipId, ct);
                return;
            }
            var nextStatus = job.State == JobState.Running ? ClipUpscaleStatus.Running : ClipUpscaleStatus.Failed;
            await db.OutputClips
                .Where(c => c.Id == clipId)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.UpscaleStatus, nextStatus), ct);

            await eventBus.PublishClipUpscaledAsync(new ClipUpscaledEvent(
                eventBus.NextSeq(),
                clipId,
                nextStatus.ToString(),
                null,
                null,
                job.State == JobState.Failed ? job.LastError : null), ct);
        }

        await eventBus.PublishJobChangedAsync(new JobChangedEvent(
            eventBus.NextSeq(),
            job.Id,
            job.BatchId,
            job.State.ToString(),
            job.AttemptCount,
            job.FailureKind?.ToString(),
            job.LastError,
            job.QueueOrder,
            job.SceneBoardId,
            job.ShotCode,
            job.Label), ct);
    }

    private async Task PublishQueueStateAsync(StudioDbContext db, bool paused, string? reason, QueuePauseDetailsDto? pauseDetails, CancellationToken ct)
    {
        var pending = await db.Jobs.CountAsync(j => j.State == JobState.Pending, ct);
        var active = await db.Jobs.CountAsync(j =>
            j.State == JobState.PreparingAssets || j.State == JobState.Submitted || j.State == JobState.Running || j.State == JobState.Ingesting, ct);
        var failed = await db.Jobs.CountAsync(j => j.State == JobState.Failed, ct);

        await eventBus.PublishQueueStateAsync(new QueueStateEvent(
            eventBus.NextSeq(), paused, reason, pending, active, failed, pauseDetails), ct);
    }

    private static async Task SetSettingAsync(StudioDbContext db, string key, string value, CancellationToken ct)
    {
        var s = await db.Settings.FindAsync([key], ct);
        if (s is null) db.Settings.Add(new Setting { Key = key, Value = value });
        else s.Value = value;
    }

    private static bool IsOomError(string? message, string? excType)
    {
        var combined = $"{excType} {message}";
        return combined.Contains("OutOfMemory", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("out of memory", StringComparison.OrdinalIgnoreCase) ||
               combined.Contains("CUDA error: out of memory", StringComparison.OrdinalIgnoreCase);
    }

    private static Dictionary<string, JsonNode?> DeserializeParams(string json)
    {
        var obj = JsonNode.Parse(json)?.AsObject();
        var dict = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
        if (obj is null) return dict;
        foreach (var (k, v) in obj)
            dict[k] = v?.DeepClone();
        return dict;
    }
}
