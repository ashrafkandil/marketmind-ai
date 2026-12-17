namespace MarketMind.Domain.Common;

/// <summary>UTC normalization and validation helpers for domain instants.</summary>
public static class UtcInstant
{
    /// <summary>Returns the instant normalized to UTC (offset zero).</summary>
    public static DateTimeOffset Normalize(DateTimeOffset value) => value.ToUniversalTime();

    /// <summary>
    /// Returns the instant normalized to UTC and requires midnight UTC
    /// (date-only daily session timestamp).
    /// </summary>
    public static DateTimeOffset RequireUtcMidnight(DateTimeOffset value, string parameterName)
    {
        var utc = value.ToUniversalTime();
        if (utc.TimeOfDay != TimeSpan.Zero)
        {
            throw new ArgumentException($"{parameterName} must be midnight UTC for daily observations.", parameterName);
        }

        return utc;
    }

    public static string ToIsoDate(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
}
