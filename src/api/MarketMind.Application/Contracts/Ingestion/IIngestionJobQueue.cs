namespace MarketMind.Application.Contracts.Ingestion;

public sealed record IngestionJob(Guid RunId, string SourceName, IReadOnlyList<string> SeriesIds);

/// <summary>In-process work queue consumed by the ingestion BackgroundService.</summary>
public interface IIngestionJobQueue
{
    ValueTask EnqueueAsync(IngestionJob job, CancellationToken cancellationToken);

    IAsyncEnumerable<IngestionJob> ReadAllAsync(CancellationToken cancellationToken);
}
