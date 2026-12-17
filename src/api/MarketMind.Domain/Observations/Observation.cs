using MarketMind.Domain.Common;

namespace MarketMind.Domain.Observations;

/// <summary>
/// Canonical observation with explicit vintage and availability time.
/// Identity is (TenantId, InstrumentId, ObservedAt, VintageId).
/// </summary>
public sealed class Observation
{
    private const decimal MaxValue = 999_999_999_999.999999m;

    private Observation()
    {
    }

    public string TenantId { get; private set; } = string.Empty;
    public Guid InstrumentId { get; private set; }
    public DateTimeOffset ObservedAt { get; private set; }
    public Guid VintageId { get; private set; }
    public decimal Value { get; private set; }
    public DateTimeOffset AvailableAt { get; private set; }
    public Guid SourceSnapshotId { get; private set; }

    public static Observation Create(
        string tenantId,
        Guid instrumentId,
        DateTimeOffset observedAt,
        Guid vintageId,
        decimal value,
        DateTimeOffset availableAt,
        Guid sourceSnapshotId)
    {
        if (string.IsNullOrWhiteSpace(tenantId))
        {
            throw new ArgumentException("Tenant id must not be empty.", nameof(tenantId));
        }

        if (instrumentId == Guid.Empty)
        {
            throw new ArgumentException("Instrument id must not be empty.", nameof(instrumentId));
        }

        if (vintageId == Guid.Empty)
        {
            throw new ArgumentException("Vintage id must not be empty.", nameof(vintageId));
        }

        if (sourceSnapshotId == Guid.Empty)
        {
            throw new ArgumentException("Source snapshot id must not be empty.", nameof(sourceSnapshotId));
        }

        if (value <= 0m)
        {
            throw new ArgumentException("Observation value must be positive.", nameof(value));
        }

        if (decimal.Round(value, 6) != value)
        {
            throw new ArgumentException("Observation value must have at most 6 decimal places (numeric(18,6)).", nameof(value));
        }

        if (value > MaxValue)
        {
            throw new ArgumentException("Observation value exceeds the numeric(18,6) range.", nameof(value));
        }

        var observedUtc = UtcInstant.RequireUtcMidnight(observedAt, nameof(observedAt));
        var availableUtc = UtcInstant.Normalize(availableAt);
        if (availableUtc < observedUtc)
        {
            throw new ArgumentException("AvailableAt must not be earlier than ObservedAt.", nameof(availableAt));
        }

        return new Observation
        {
            TenantId = tenantId.Trim(),
            InstrumentId = instrumentId,
            ObservedAt = observedUtc,
            VintageId = vintageId,
            Value = value,
            AvailableAt = availableUtc,
            SourceSnapshotId = sourceSnapshotId,
        };
    }
}
