using System.Globalization;
using System.Text;
using MarketMind.Application.Common;
using MarketMind.Application.Contracts.Ingestion;
using MarketMind.Domain.Instruments;
using MarketMind.Domain.Observations;

namespace MarketMind.Infrastructure.Ingestion;

/// <summary>
/// Normalizes the synthetic daily CSV ("observation_date,value") into canonical
/// observations. Invalid rows are quarantined with a reason instead of being
/// loaded; unit/currency/frequency/timezone mismatches fail the snapshot.
/// </summary>
public sealed class SyntheticCsvNormalizer : ISourceNormalizer
{
    private const string ExpectedHeader = "observation_date,value";
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public string SourceName => SyntheticWtiSourceAdapter.SyntheticSourceName;

    public NormalizationResult Normalize(
        SourceFetchResult fetch,
        Instrument instrument,
        Guid sourceSnapshotId,
        Guid vintageId,
        DateTimeOffset availableAt)
    {
        if (!string.Equals(fetch.SourceName, SourceName, StringComparison.Ordinal))
        {
            throw new ValidationException("Normalizer source mismatch.");
        }

        if (!string.Equals(fetch.Instrument.SourceSeriesId, instrument.SourceSeriesId, StringComparison.Ordinal))
        {
            throw new ValidationException("Series id mismatch between source metadata and stored instrument.");
        }

        ValidateUnits(fetch, instrument);

        string text;
        try
        {
            text = StrictUtf8.GetString(fetch.Content);
        }
        catch (DecoderFallbackException)
        {
            throw new ValidationException("Source snapshot is not valid UTF-8.");
        }

        if (text.Length > 0 && text[0] == '\uFEFF')
        {
            text = text[1..];
        }

        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n');

        var headerIndex = Array.FindIndex(lines, line => !string.IsNullOrWhiteSpace(line));
        if (headerIndex < 0)
        {
            throw new ValidationException("Source snapshot is empty.");
        }

        var header = lines[headerIndex].Trim().ToLowerInvariant();
        if (!string.Equals(header, ExpectedHeader, StringComparison.Ordinal))
        {
            throw new ValidationException("Unexpected CSV header. Expected 'observation_date,value'.");
        }

        var observations = new List<Observation>();
        var quarantined = new List<QuarantineDraft>();
        var seenDates = new HashSet<DateOnly>();
        var dataRowNumber = 0;
        var normalizedAvailableAt = availableAt.ToUniversalTime();

        for (var lineIndex = headerIndex + 1; lineIndex < lines.Length; lineIndex++)
        {
            var rawLine = lines[lineIndex];
            if (string.IsNullOrWhiteSpace(rawLine))
            {
                continue;
            }

            dataRowNumber++;
            var safeRaw = rawLine.Length > 1000 ? rawLine[..1000] : rawLine;
            var fields = ParseCsvLine(rawLine);
            if (fields is null || fields.Count != 2)
            {
                quarantined.Add(new QuarantineDraft(dataRowNumber, safeRaw, "Malformed row: expected 2 CSV columns (observation_date,value)."));
                continue;
            }

            var dateText = fields[0].Trim();
            if (!DateOnly.TryParseExact(dateText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            {
                quarantined.Add(new QuarantineDraft(dataRowNumber, safeRaw, "Invalid observation_date (expected YYYY-MM-DD)."));
                continue;
            }

            var valueText = fields[1].Trim();
            if (!decimal.TryParse(valueText, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
            {
                quarantined.Add(new QuarantineDraft(dataRowNumber, safeRaw, "Invalid value (expected a decimal number using '.' as separator)."));
                continue;
            }

            if (value <= 0m)
            {
                quarantined.Add(new QuarantineDraft(dataRowNumber, safeRaw, "Value must be positive."));
                continue;
            }

            if (decimal.Round(value, 6) != value)
            {
                quarantined.Add(new QuarantineDraft(dataRowNumber, safeRaw, "Value has more than 6 decimal places."));
                continue;
            }

            if (seenDates.Contains(day))
            {
                quarantined.Add(new QuarantineDraft(dataRowNumber, safeRaw, "Duplicate observation_date in snapshot."));
                continue;
            }

            var observedAt = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            if (observedAt > normalizedAvailableAt)
            {
                quarantined.Add(new QuarantineDraft(dataRowNumber, safeRaw, "Observation date is later than the snapshot availability time."));
                continue;
            }

            try
            {
                var observation = Observation.Create(
                    instrument.TenantId,
                    instrument.Id,
                    observedAt,
                    vintageId,
                    value,
                    normalizedAvailableAt,
                    sourceSnapshotId);

                seenDates.Add(day);
                observations.Add(observation);
            }
            catch (ArgumentException ex)
            {
                quarantined.Add(new QuarantineDraft(dataRowNumber, safeRaw, ex.Message));
            }
        }

        observations.Sort((left, right) => left.ObservedAt.CompareTo(right.ObservedAt));
        return new NormalizationResult(observations, quarantined);
    }

    private static void ValidateUnits(SourceFetchResult fetch, Instrument instrument)
    {
        if (!string.Equals(fetch.Instrument.Unit.Trim(), instrument.Unit.Trim(), StringComparison.Ordinal) ||
            !string.Equals(fetch.Instrument.Currency.Trim(), instrument.Currency.Trim(), StringComparison.Ordinal) ||
            !string.Equals(fetch.Instrument.Frequency.Trim(), instrument.Frequency.Trim(), StringComparison.Ordinal) ||
            !string.Equals(fetch.Instrument.Timezone.Trim(), instrument.Timezone.Trim(), StringComparison.Ordinal))
        {
            throw new ValidationException("Unit, currency, frequency or timezone mismatch between source metadata and the stored instrument. The snapshot was not loaded.");
        }

        if (!string.Equals(fetch.Instrument.Unit.Trim(), "USD per barrel", StringComparison.Ordinal))
        {
            throw new ValidationException("Unsupported unit for the synthetic WTI source. Expected 'USD per barrel'.");
        }
    }

    /// <summary>Minimal RFC 4180-style parser for two-column rows with optional double quotes.</summary>
    private static List<string>? ParseCsvLine(string line)
    {
        var fields = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"')
                    {
                        current.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    current.Append(ch);
                }
            }
            else if (ch == '"' && current.Length == 0)
            {
                inQuotes = true;
            }
            else if (ch == ',')
            {
                fields.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(ch);
            }
        }

        if (inQuotes)
        {
            return null;
        }

        fields.Add(current.ToString());
        return fields;
    }
}
