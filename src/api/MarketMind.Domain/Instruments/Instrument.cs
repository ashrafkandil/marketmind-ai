using System.Text.RegularExpressions;
using MarketMind.Domain.Common;

namespace MarketMind.Domain.Instruments;

/// <summary>
/// Canonical description of a time series (instrument) and its units.
/// </summary>
public sealed class Instrument
{
    private static readonly Regex CurrencyPattern = new("^[A-Z]{3}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private Instrument()
    {
    }

    public Guid Id { get; private set; }
    public string TenantId { get; private set; } = string.Empty;
    public string SourceName { get; private set; } = string.Empty;
    public string SourceSeriesId { get; private set; } = string.Empty;
    public string Commodity { get; private set; } = string.Empty;
    public string Unit { get; private set; } = string.Empty;
    public string Currency { get; private set; } = string.Empty;
    public string Frequency { get; private set; } = string.Empty;
    public string Timezone { get; private set; } = string.Empty;
    public bool IsSimulated { get; private set; }
    public string DataLabel { get; private set; } = string.Empty;

    /// <summary>Optimistic concurrency token. Incremented on every metadata update.</summary>
    public long RowVersion { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static Instrument Create(
        Guid id,
        string tenantId,
        string sourceName,
        string sourceSeriesId,
        string commodity,
        string unit,
        string currency,
        string frequency,
        string timezone,
        bool isSimulated,
        string dataLabel,
        DateTimeOffset createdAt)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Instrument id must not be empty.", nameof(id));
        }

        var instrument = new Instrument
        {
            Id = id,
            TenantId = RequireText(tenantId, nameof(tenantId), 128),
            SourceName = RequireText(sourceName, nameof(sourceName), 100),
            SourceSeriesId = RequireText(sourceSeriesId, nameof(sourceSeriesId), 200),
            Commodity = RequireText(commodity, nameof(commodity), 200),
            Unit = RequireText(unit, nameof(unit), 100),
            Currency = currency,
            Frequency = RequireText(frequency, nameof(frequency), 32),
            Timezone = RequireText(timezone, nameof(timezone), 64),
            IsSimulated = isSimulated,
            DataLabel = RequireText(dataLabel, nameof(dataLabel), 500),
            RowVersion = 0,
            CreatedAt = UtcInstant.Normalize(createdAt),
        };

        instrument.ValidateMetadata();
        return instrument;
    }

    /// <summary>Updates descriptive metadata. Source identity is immutable.</summary>
    public void UpdateMetadata(
        string commodity,
        string unit,
        string currency,
        string frequency,
        string timezone,
        bool isSimulated,
        string dataLabel)
    {
        Commodity = RequireText(commodity, nameof(commodity), 200);
        Unit = RequireText(unit, nameof(unit), 100);
        Currency = currency;
        Frequency = RequireText(frequency, nameof(frequency), 32);
        Timezone = RequireText(timezone, nameof(timezone), 64);
        IsSimulated = isSimulated;
        DataLabel = RequireText(dataLabel, nameof(dataLabel), 500);
        ValidateMetadata();
        RowVersion++;
    }

    private void ValidateMetadata()
    {
        if (!CurrencyPattern.IsMatch(Currency))
        {
            throw new ArgumentException("Currency must be a 3-letter uppercase ISO 4217 code.", nameof(Currency));
        }

        if (!string.Equals(Frequency, "daily", StringComparison.Ordinal))
        {
            throw new ArgumentException("Only 'daily' frequency is supported in the first milestone.", nameof(Frequency));
        }

        if (IsSimulated && string.IsNullOrWhiteSpace(DataLabel))
        {
            throw new ArgumentException("Simulated data must carry an explicit data label.", nameof(DataLabel));
        }
    }

    private static string RequireText(string value, string name, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException($"{name} must not be empty.", name);
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ArgumentException($"{name} must not exceed {maxLength} characters.", name);
        }

        return trimmed;
    }
}
