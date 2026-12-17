using MarketMind.Application.Contracts.Analytics;

namespace MarketMind.Application.UseCases.Queries;

public sealed record QueryOptions(double StaleAfterHours);

public sealed record InstrumentDto(
    Guid Id,
    string SourceName,
    string SourceSeriesId,
    string Commodity,
    string Unit,
    string Currency,
    string Frequency,
    string Timezone,
    bool IsSimulated,
    string DataLabel);

public sealed record UnitsDto(string Unit, string Currency, string Frequency, string Timezone);

public sealed record FreshnessDto(
    DateTimeOffset? LatestObservedAt,
    DateTimeOffset? LatestAvailableAt,
    double? AgeHours,
    bool IsStale,
    double StaleAfterHours,
    bool IsSimulated,
    string DataLabel,
    int ObservationCount);

public sealed record ObservationDto(
    DateTimeOffset ObservedAt,
    DateTimeOffset AvailableAt,
    Guid VintageId,
    decimal Value,
    Guid SourceSnapshotId);

public sealed record SeriesObservationsResponse(
    InstrumentDto Instrument,
    DateTimeOffset? From,
    DateTimeOffset? To,
    DateTimeOffset AsOf,
    string Frequency,
    UnitsDto Units,
    FreshnessDto Freshness,
    IReadOnlyList<ObservationDto> Observations);

public sealed record AnomalyDto(
    DateTimeOffset ObservedAt,
    string Date,
    string Method,
    double Score,
    double Threshold,
    string ModelVersion,
    string Explanation);

public sealed record AnomaliesResponse(
    Guid InstrumentId,
    string Method,
    string? ModelVersion,
    Guid? AnalysisRunId,
    DateTimeOffset? ComputedAt,
    DateTimeOffset? InputCutoff,
    string? DataLabel,
    IReadOnlyList<AnomalyDto> Anomalies);

public sealed record SeriesAnalyticsResponse(
    Guid InstrumentId,
    string Method,
    string ModelVersion,
    Guid AnalysisRunId,
    DateTimeOffset ComputedAt,
    DateTimeOffset InputCutoff,
    int ObservationCount,
    int AnomalyCount,
    string DataLabel,
    IReadOnlyList<string> MissingSessions,
    IReadOnlyList<RollingAnalyticsPoint> Points,
    IReadOnlyList<RollingAnomaly> Anomalies);

public sealed record IngestionRunDto(
    Guid JobId,
    string Status,
    string Source,
    IReadOnlyList<string> SeriesIds,
    DateTimeOffset RequestedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    Guid? SnapshotId,
    Guid? InstrumentId,
    int InsertedCount,
    int UpdatedCount,
    int UnchangedCount,
    int QuarantinedCount,
    string? AnalysisStatus,
    Guid? AnalysisRunId,
    string? ErrorMessage);

public sealed record IngestionAcceptedResponse(Guid JobId, string Status, string StatusUrl);

public sealed record DiagnosticsDto(
    string Provider,
    int CapabilityVersion,
    string SchemaVersion,
    IReadOnlyDictionary<string, bool> Capabilities,
    IReadOnlyList<string> RequiredCapabilities,
    double StaleAfterHours,
    bool AdminApiConfigured,
    bool AiTokenConfigured,
    string AiBaseUrl,
    IReadOnlyList<string> IngestionSources,
    bool SimulatedDataOnly);
