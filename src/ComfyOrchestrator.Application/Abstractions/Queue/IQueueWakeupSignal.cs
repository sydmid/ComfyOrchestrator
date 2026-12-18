namespace ComfyOrchestrator.Application.Abstractions.Queue;

public interface IQueueWakeupSignal
{
    void Wake();
    Task WaitAsync(TimeSpan timeout, CancellationToken ct);
}
