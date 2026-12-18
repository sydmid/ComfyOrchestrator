namespace ComfyOrchestrator.Application.Abstractions.Queue;

public interface IQueueWakeupSignal
{
    void Wake();
    void RequestFailureCounterReset();
    bool ConsumeFailureCounterReset();
    Task WaitAsync(TimeSpan timeout, CancellationToken ct);
}
