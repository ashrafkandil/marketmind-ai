namespace MarketMind.Domain.Forecasting;

/// <summary>Scaffolded contract type for an immutable forecast run (later milestone).</summary>
public sealed record ForecastRun(
    Guid Id,
    string TenantId,
    Guid InstrumentId,
    DateTimeOffset TrainingCutoff,
    int Horizon,
    int Fold,
    string ModelConfigJson,
    DateTimeOffset CreatedAt);

/// <summary>Scaffolded contract type for one evaluated forecast point.</summary>
public sealed record ForecastPoint(
    Guid Id,
    Guid ForecastRunId,
    DateTimeOffset TargetDate,
    decimal? Predicted,
    decimal? Actual,
    decimal? Baseline,
    string ModelName);
