namespace ComfyOrchestrator.Application.Abstractions.Queue;

public interface IPipelineWakeupSignal
{
    void Wake();
    Task WaitAsync(TimeSpan timeout, CancellationToken ct);
}
