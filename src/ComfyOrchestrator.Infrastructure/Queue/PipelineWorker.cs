using ComfyOrchestrator.Application.Abstractions.Queue;
using ComfyOrchestrator.Application.Features.Pipelines;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ComfyOrchestrator.Infrastructure.Queue;

/// <summary>
/// Lightweight durable reconciliation worker for PipelineRun DAGs.
/// Runs on startup (surviving API restarts) and wakes on pipeline signals or short poll ticks
/// to advance sequential nodes, reconcile external QueueService retries, and stay isolated from GpuWorker.
/// </summary>
public sealed class PipelineWorker(
    IServiceScopeFactory scopeFactory,
    IPipelineWakeupSignal wakeup,
    ILogger<PipelineWorker> logger) : BackgroundService
{
    private static readonly TimeSpan IdlePollInterval = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan ActivePollInterval = TimeSpan.FromMilliseconds(150);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Startup reconciliation pass so in-flight runs survive API restarts
        try
        {
            await TickAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Startup pipeline reconciliation failed; will retry on poll loop.");
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var didWork = false;
            try
            {
                didWork = await TickAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "PipelineWorker loop error.");
            }

            try
            {
                await wakeup.WaitAsync(didWork ? ActivePollInterval : IdlePollInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task<bool> TickAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var orchestrator = scope.ServiceProvider.GetRequiredService<PipelineOrchestrator>();
        return await orchestrator.ReconcileActiveRunsAsync(ct);
    }
}
