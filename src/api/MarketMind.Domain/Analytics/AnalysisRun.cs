using MarketMind.Domain.Common;

namespace MarketMind.Domain.Analytics;

/// <summary>Immutable record of one analytics computation and its inputs.</summary>
public sealed class AnalysisRun
{
    private AnalysisRun()
    {
    }

    public Guid Id { get; private set; }
    public string TenantId { get; private set; } = string.Empty;
    public Guid InstrumentId { get; private set; }
    public string Method { get; private set; } = string.Empty;
    public string ModelVersion { get; private set; } = string.Empty;
    public string ParametersJson { get; private set; } = "{}";
    public DateTimeOffset ComputedAt { get; private set; }
    public DateTimeOffset InputCutoff { get; private set; }
    public int ObservationCount { get; private set; }
    public int AnomalyCount { get; private set; }
    public string ResultJson { get; private set; } = "{}";
    public string DataLabel { get; private set; } = string.Empty;

    public static AnalysisRun Create(
        Guid id,
        string tenantId,
        Guid instrumentId,
        string method,
        string modelVersion,
        string parametersJson,
        DateTimeOffset computedAt,
        DateTimeOffset inputCutoff,
        int observationCount,
        int anomalyCount,
        string resultJson,
        string dataLabel)
    {
        if (id == Guid.Empty || instrumentId == Guid.Empty)
        {
            throw new ArgumentException("Analysis run id and instrument id must not be empty.");
        }

        if (string.IsNullOrWhiteSpace(tenantId) || string.IsNullOrWhiteSpace(method) ||
            string.IsNullOrWhiteSpace(modelVersion) || string.IsNullOrWhiteSpace(dataLabel))
        {
            throw new ArgumentException("Analysis run metadata must not be empty.");
        }

        if (observationCount < 0 || anomalyCount < 0 || anomalyCount > observationCount)
        {
            throw new ArgumentException("Invalid observation or anomaly counts.");
        }

        return new AnalysisRun
        {
            Id = id,
            TenantId = tenantId.Trim(),
            InstrumentId = instrumentId,
            Method = method.Trim(),
            ModelVersion = modelVersion.Trim(),
            ParametersJson = parametersJson,
            ComputedAt = UtcInstant.Normalize(computedAt),
            InputCutoff = UtcInstant.Normalize(inputCutoff),
            ObservationCount = observationCount,
            AnomalyCount = anomalyCount,
            ResultJson = resultJson,
            DataLabel = dataLabel.Trim(),
        };
    }
}
