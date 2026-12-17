using MarketMind.Domain.Analytics;

namespace MarketMind.Application.Contracts.Persistence;

public sealed record AnalysisResultBundle(AnalysisRun Run, IReadOnlyList<Anomaly> Anomalies);

/// <summary>Immutable analysis runs and their anomaly flags.</summary>
public interface IAnalysisRunRepository
{
    Task AddAsync(AnalysisRun run, IReadOnlyList<Anomaly> anomalies, CancellationToken cancellationToken);

    /// <summary>Latest run (ComputedAt descending, Id descending) plus its anomalies ordered by ObservedAt.</summary>
    Task<AnalysisResultBundle?> GetLatestAsync(Guid instrumentId, string method, CancellationToken cancellationToken);
}
