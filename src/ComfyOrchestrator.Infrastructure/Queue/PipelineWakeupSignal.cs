using ComfyOrchestrator.Application.Abstractions.Queue;

namespace ComfyOrchestrator.Infrastructure.Queue;

public sealed class PipelineWakeupSignal : IPipelineWakeupSignal
{
    private readonly SemaphoreSlim _sem = new(0, 1);

    public void Wake()
    {
        if (_sem.CurrentCount == 0)
        {
            try { _sem.Release(); } catch (SemaphoreFullException) { /* already signaled */ }
        }
    }

    public async Task WaitAsync(TimeSpan timeout, CancellationToken ct)
    {
        await _sem.WaitAsync(timeout, ct);
    }
}
