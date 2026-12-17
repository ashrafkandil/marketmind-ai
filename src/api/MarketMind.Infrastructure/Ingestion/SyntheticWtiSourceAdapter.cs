using System.Text.RegularExpressions;
using MarketMind.Application.Common;
using MarketMind.Application.Contracts.Ingestion;

namespace MarketMind.Infrastructure.Ingestion;

/// <summary>
/// Allowlisted ingestion adapter for the checked-in synthetic WTI-like daily
/// series. It reads one server-configured local file, enforces a size cap and
/// never fetches arbitrary URLs.
/// </summary>
public sealed class SyntheticWtiSourceAdapter : ISourceAdapter
{
    public const string SyntheticSourceName = "synthetic-wti";
    public const string SyntheticSeriesId = "SYN-WTI-DAILY";

    private static readonly Regex CurrencyPattern = new("^[A-Z]{3}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly SourceOptions _options;
    private readonly int _maxSnapshotBytes;
    private readonly string _workspaceRoot;
    private readonly TimeProvider _timeProvider;

    public SyntheticWtiSourceAdapter(
        SourceOptions options,
        int maxSnapshotBytes,
        string workspaceRoot,
        TimeProvider timeProvider)
    {
        _options = options;
        _maxSnapshotBytes = maxSnapshotBytes;
        _workspaceRoot = workspaceRoot;
        _timeProvider = timeProvider;
    }

    public string SourceName => SyntheticSourceName;

    public IReadOnlyList<string> SupportedSeriesIds { get; } = [SyntheticSeriesId];

    public async Task<SourceFetchResult> FetchAsync(SourceFetchRequest request, CancellationToken cancellationToken)
    {
        if (!string.Equals(request.SourceName, SourceName, StringComparison.Ordinal))
        {
            throw new ValidationException("Source adapter mismatch.");
        }

        if (request.SeriesIds.Count != 1 ||
            !string.Equals(request.SeriesIds[0], SyntheticSeriesId, StringComparison.Ordinal))
        {
            throw new ValidationException($"The synthetic source supports only series '{SyntheticSeriesId}'.");
        }

        ValidateDescriptor();

        var candidatePath = Path.IsPathRooted(_options.FilePath)
            ? _options.FilePath
            : Path.Combine(_workspaceRoot, _options.FilePath);
        var fullPath = Path.GetFullPath(candidatePath);
        var info = new FileInfo(fullPath);
        if (!info.Exists)
        {
            throw new ValidationException("The configured synthetic source file is not available.");
        }

        if (_maxSnapshotBytes <= 0 || info.Length > _maxSnapshotBytes)
        {
            throw new ValidationException($"Source snapshot exceeds the configured size cap of {_maxSnapshotBytes} bytes.");
        }

        var content = await File.ReadAllBytesAsync(fullPath, cancellationToken);
        if (content.LongLength > _maxSnapshotBytes)
        {
            throw new ValidationException($"Source snapshot exceeds the configured size cap of {_maxSnapshotBytes} bytes.");
        }

        var descriptor = new InstrumentDescriptor(
            SyntheticSeriesId,
            _options.Commodity.Trim(),
            _options.Unit.Trim(),
            _options.Currency.Trim(),
            _options.Frequency.Trim(),
            _options.Timezone.Trim());

        return new SourceFetchResult(
            SourceName,
            descriptor,
            content,
            "text/csv; charset=utf-8",
            _options.SourceUrl.Trim(),
            _options.LicenseNote.Trim(),
            _options.IsSimulated,
            _options.DataLabel.Trim(),
            _timeProvider.GetUtcNow());
    }

    private void ValidateDescriptor()
    {
        if (string.IsNullOrWhiteSpace(_options.FilePath) ||
            string.IsNullOrWhiteSpace(_options.SourceUrl) ||
            string.IsNullOrWhiteSpace(_options.LicenseNote) ||
            string.IsNullOrWhiteSpace(_options.Commodity) ||
            string.IsNullOrWhiteSpace(_options.Unit) ||
            string.IsNullOrWhiteSpace(_options.DataLabel))
        {
            throw new ValidationException("Synthetic source configuration is incomplete (file, URL, license, commodity, unit and data label are required).");
        }

        if (!CurrencyPattern.IsMatch(_options.Currency.Trim()))
        {
            throw new ValidationException("Synthetic source currency must be a 3-letter uppercase ISO 4217 code.");
        }

        if (!string.Equals(_options.Frequency.Trim(), "daily", StringComparison.Ordinal))
        {
            throw new ValidationException("Synthetic source frequency must be 'daily'.");
        }

        if (!string.Equals(_options.Timezone.Trim(), "UTC", StringComparison.Ordinal))
        {
            throw new ValidationException("Synthetic source timezone must be 'UTC' in the first milestone.");
        }

        if (_options.IsSimulated && !_options.DataLabel.Contains("SIMULATED", StringComparison.OrdinalIgnoreCase))
        {
            throw new ValidationException("Simulated sources must carry a data label that contains 'SIMULATED'.");
        }
    }
}
