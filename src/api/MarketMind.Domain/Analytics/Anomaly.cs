using MarketMind.Domain.Common;

namespace MarketMind.Domain.Analytics;

/// <summary>One anomaly flag produced by an analysis run.</summary>
public sealed class Anomaly
{
    private Anomaly()
    {
    }

    public Guid Id { get; private set; }
    public string TenantId { get; private set; } = string.Empty;
    public Guid AnalysisRunId { get; private set; }
    public Guid InstrumentId { get; private set; }
    public DateTimeOffset ObservedAt { get; private set; }
    public string Method { get; private set; } = string.Empty;
    public double Score { get; private set; }
    public double Threshold { get; private set; }
    public string ModelVersion { get; private set; } = string.Empty;
    public string Explanation { get; private set; } = string.Empty;

    public static Anomaly Create(
        Guid id,
        string tenantId,
        Guid analysisRunId,
        Guid instrumentId,
        DateTimeOffset observedAt,
        string method,
        double score,
        double threshold,
        string modelVersion,
        string explanation)
    {
        if (id == Guid.Empty || analysisRunId == Guid.Empty || instrumentId == Guid.Empty)
        {
            throw new ArgumentException("Anomaly ids must not be empty.");
        }

        if (string.IsNullOrWhiteSpace(tenantId) || string.IsNullOrWhiteSpace(method) ||
            string.IsNullOrWhiteSpace(modelVersion) || string.IsNullOrWhiteSpace(explanation))
        {
            throw new ArgumentException("Anomaly metadata must not be empty.");
        }

        if (double.IsNaN(score) || double.IsInfinity(score) || double.IsNaN(threshold) || threshold <= 0)
        {
            throw new ArgumentException("Anomaly score and threshold must be finite (threshold positive).");
        }

        if (Math.Abs(score) <= threshold)
        {
            throw new ArgumentException("Anomaly score must exceed the threshold.", nameof(score));
        }

        return new Anomaly
        {
            Id = id,
            TenantId = tenantId.Trim(),
            AnalysisRunId = analysisRunId,
            InstrumentId = instrumentId,
            ObservedAt = UtcInstant.RequireUtcMidnight(observedAt, nameof(observedAt)),
            Method = method.Trim(),
            Score = score,
            Threshold = threshold,
            ModelVersion = modelVersion.Trim(),
            Explanation = explanation.Trim(),
        };
    }
}
