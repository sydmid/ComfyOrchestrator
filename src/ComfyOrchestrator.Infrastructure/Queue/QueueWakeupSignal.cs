using System.Threading.Channels;
using ComfyOrchestrator.Application.Abstractions.Queue;

namespace ComfyOrchestrator.Infrastructure.Queue;

public sealed class QueueWakeupSignal : IQueueWakeupSignal
{
    private readonly Channel<bool> _channel = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    {
        FullMode = BoundedChannelFullMode.DropWrite
    });

    private int _resetRequested;

    public void Wake() => _channel.Writer.TryWrite(true);

    public void RequestFailureCounterReset() => Interlocked.Exchange(ref _resetRequested, 1);

    public bool ConsumeFailureCounterReset() => Interlocked.Exchange(ref _resetRequested, 0) == 1;

    public async Task WaitAsync(TimeSpan timeout, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            await _channel.Reader.WaitToReadAsync(cts.Token);
            while (_channel.Reader.TryRead(out _)) { }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Timeout elapsed — normal safety wake-up
        }
    }
}
