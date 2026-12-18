using ComfyOrchestrator.Domain.Entities;
using ComfyOrchestrator.Domain.Enums;

namespace ComfyOrchestrator.Domain.Services;

public static class JobStateMachine
{
    private static readonly Dictionary<JobState, HashSet<JobState>> Allowed = new()
    {
        [JobState.Pending] = [JobState.PreparingAssets, JobState.Cancelled],
        [JobState.PreparingAssets] = [JobState.Submitted, JobState.Pending, JobState.Failed, JobState.Cancelled],
        [JobState.Submitted] = [JobState.Running, JobState.Ingesting, JobState.Pending, JobState.Failed, JobState.Cancelled],
        [JobState.Running] = [JobState.Ingesting, JobState.Pending, JobState.Failed, JobState.Cancelled],
        [JobState.Ingesting] = [JobState.Completed, JobState.Failed],
        [JobState.Failed] = [JobState.Pending],
        [JobState.Completed] = [],
        [JobState.Cancelled] = []
    };

    public static bool CanTransition(JobState from, JobState to)
        => Allowed.TryGetValue(from, out var set) && set.Contains(to);

    public static void Transition(Job job, JobState to, TimeProvider timeProvider, FailureKind? failureKind = null, string? error = null)
    {
        if (!CanTransition(job.State, to))
            throw new InvalidOperationException($"Illegal job state transition from {job.State} to {to}.");

        var now = timeProvider.GetUtcNow();
        job.State = to;
        job.UpdatedAt = now;

        if (to == JobState.PreparingAssets && job.StartedAt is null)
            job.StartedAt = now;

        if (to is JobState.Completed or JobState.Failed or JobState.Cancelled)
            job.CompletedAt = now;

        if (to == JobState.Pending)
        {
            job.CompletedAt = null;
            job.CancelRequested = false;
        }

        if (failureKind.HasValue)
            job.FailureKind = failureKind.Value;
        else if (to is JobState.Pending or JobState.Completed)
            job.FailureKind = null;

        if (error is not null)
            job.LastError = error.Length > 2000 ? error[..2000] : error;
        else if (to is JobState.Completed or JobState.Cancelled)
            job.LastError = null;
    }

    public static bool IsActiveState(JobState state)
        => state is JobState.PreparingAssets or JobState.Submitted or JobState.Running;

    public static bool IsTerminal(JobState state)
        => state is JobState.Completed or JobState.Failed or JobState.Cancelled;
}
