using MarketMind.Application.Contracts.Ingestion;
using MarketMind.Application.UseCases.Ingestion;

namespace MarketMind.Api.BackgroundServices;

/// <summary>
/// BackgroundService consumer that processes queued ingestion jobs in a fresh
/// DI scope per job. Jobs are processed sequentially in this slice.
/// </summary>
public sealed class IngestionBackgroundService : BackgroundService
{
    private readonly IIngestionJobQueue _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<IngestionBackgroundService> _logger;

    public IngestionBackgroundService(
        IIngestionJobQueue queue,
        IServiceScopeFactory scopeFactory,
        ILogger<IngestionBackgroundService> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var job in _queue.ReadAllAsync(stoppingToken))
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var processor = scope.ServiceProvider.GetRequiredService<IngestionProcessor>();
                    await processor.ProcessAsync(job, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Unhandled error while processing ingestion job {RunId}.", job.RunId);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }
    }
}
