namespace MarketMind.Application.Contracts.Analytics;

/// <summary>Supported analytics methods and their immutable model versions.</summary>
public static class AnalyticsMethod
{
    public const string RobustZScoreMadReturns = "robust-zscore-mad-returns-v1";
    public const string ModelVersion = "rolling-mad-v1.0.0";
}

public sealed record AnalyticsDefaults(
    int RollingWindow,
    int BaselineWindow,
    double Threshold,
    int MinBaselineObservations);

public sealed record RollingAnalyticsParameters(
    int RollingWindow,
    int BaselineWindow,
    double Threshold,
    int MinBaselineObservations);

public sealed record AnalyticsObservationInput(DateTimeOffset ObservedAt, decimal Value);

public sealed record RollingAnalyticsRequest(
    string InstrumentId,
    string Method,
    RollingAnalyticsParameters Parameters,
    string Frequency,
    IReadOnlyList<AnalyticsObservationInput> Observations);

public sealed record RollingAnalyticsPoint(
    DateTimeOffset ObservedAt,
    double? LogReturn,
    double? RollingPriceMean,
    double? RollingPriceStd,
    double? RollingMean,
    double? RollingStd,
    double? BaselineMedian,
    double? BaselineMad,
    double? Scale,
    string ScaleMethod,
    double? ModifiedZScore,
    bool IsAnomaly,
    bool IsGapReturn,
    int WindowObservations,
    int MissingInBaselineWindow);

public sealed record RollingAnomaly(
    DateTimeOffset ObservedAt,
    string Date,
    double Score,
    double Threshold,
    string Explanation);

public sealed record RollingAnalyticsResponse(
    string Method,
    string ModelVersion,
    RollingAnalyticsParameters Parameters,
    int ObservationCount,
    IReadOnlyList<string> MissingSessions,
    IReadOnlyList<RollingAnalyticsPoint> Points,
    IReadOnlyList<RollingAnomaly> Anomalies);

/// <summary>Private typed API client to the Python analytics service.</summary>
public interface ITimeSeriesAnalyticsClient
{
    Task<RollingAnalyticsResponse> ComputeRollingAsync(RollingAnalyticsRequest request, CancellationToken cancellationToken);
}
