namespace MarketMind.Application.Contracts.Persistence;

public enum TimeBucketFrequency
{
    Daily,
    Weekly,
    Monthly,
}

public enum MissingValuePolicy
{
    /// <summary>Missing UTC buckets are omitted; nothing is filled or interpolated.</summary>
    OmitMissingBuckets,
}

/// <summary>
/// As-of aggregation query. Buckets are UTC calendar buckets:
/// daily = 00:00 UTC, weekly = Monday 00:00 UTC (ISO week), monthly = first day 00:00 UTC.
/// </summary>
public sealed record TimeSeriesAggregationQuery(
    Guid InstrumentId,
    DateTimeOffset? From,
    DateTimeOffset? To,
    DateTimeOffset AsOf,
    TimeBucketFrequency Frequency,
    MissingValuePolicy MissingValuePolicy = MissingValuePolicy.OmitMissingBuckets);

public sealed record TimeSeriesBucket(
    DateTimeOffset BucketStart,
    decimal ClosingValue,
    int ObservationCount,
    DateTimeOffset LatestAvailableAt,
    Guid ClosingVintageId);

/// <summary>Provider-side time bucketing (window functions stay inside the adapter).</summary>
public interface ITimeSeriesAnalytics
{
    Task<IReadOnlyList<TimeSeriesBucket>> AggregateAsOfAsync(
        TimeSeriesAggregationQuery query,
        CancellationToken cancellationToken);
}
