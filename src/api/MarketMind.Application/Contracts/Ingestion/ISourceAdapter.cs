namespace MarketMind.Application.Contracts.Ingestion;

/// <summary>Normalized instrument metadata reported by an allowlisted source adapter.</summary>
public sealed record InstrumentDescriptor(
    string SourceSeriesId,
    string Commodity,
    string Unit,
    string Currency,
    string Frequency,
    string Timezone);

public sealed record SourceFetchRequest(string SourceName, IReadOnlyList<string> SeriesIds);

/// <summary>Raw snapshot bytes plus provenance. The bytes are stored unchanged.</summary>
public sealed record SourceFetchResult(
    string SourceName,
    InstrumentDescriptor Instrument,
    byte[] Content,
    string ContentType,
    string SourceUrl,
    string LicenseNote,
    bool IsSimulated,
    string DataLabel,
    DateTimeOffset RetrievedAt);

/// <summary>Allowlisted source adapter. Adapters never accept arbitrary URLs from callers.</summary>
public interface ISourceAdapter
{
    string SourceName { get; }

    IReadOnlyList<string> SupportedSeriesIds { get; }

    Task<SourceFetchResult> FetchAsync(SourceFetchRequest request, CancellationToken cancellationToken);
}

public interface ISourceAdapterRegistry
{
    IReadOnlyList<string> SourceNames { get; }

    ISourceAdapter Get(string sourceName);

    /// <exception cref="Common.ValidationException">Source is not allowlisted or the series ids are unsupported.</exception>
    void ValidateRequest(string sourceName, IReadOnlyList<string> seriesIds);
}
