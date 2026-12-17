using MarketMind.Domain.Observations;

namespace MarketMind.Application.Contracts.Persistence;

public sealed record ObservationWriteResult(int Inserted, int Updated, int Unchanged)
{
    public int Total => Inserted + Updated + Unchanged;
}

/// <summary>Observation persistence port with explicit as-of vintage selection.</summary>
public interface IObservationStore
{
    /// <summary>
    /// Idempotent batch upsert on (TenantId, InstrumentId, ObservedAt, VintageId).
    /// Identical rows are counted as unchanged; revisions use a new VintageId.
    /// </summary>
    Task<ObservationWriteResult> UpsertBatchAsync(IReadOnlyList<Observation> observations, CancellationToken cancellationToken);

    /// <summary>
    /// Returns, for each observed date in range, the row with the latest
    /// AvailableAt not later than asOf (tie-break: VintageId descending).
    /// </summary>
    Task<IReadOnlyList<Observation>> GetAsOfAsync(
        Guid instrumentId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        DateTimeOffset asOf,
        CancellationToken cancellationToken);
}
