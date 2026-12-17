using System.Text;
using MarketMind.Application.Common;
using MarketMind.Application.Contracts.Ingestion;
using MarketMind.Domain.Instruments;
using MarketMind.Infrastructure.Ingestion;
using MarketMind.Tests.Fakes;
using Xunit;

namespace MarketMind.Tests;

public sealed class SyntheticIngestionTests
{
    private static readonly DateTimeOffset RetrievedAt = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private static SourceOptions SampleOptions() => new()
    {
        FilePath = "sample.csv",
        SourceUrl = "repo://samples/synthetic-wti-daily.csv",
        LicenseNote = "CC0-1.0 synthetic test data",
        Commodity = "WTI Crude Oil (synthetic)",
        Unit = "USD per barrel",
        Currency = "USD",
        Frequency = "daily",
        Timezone = "UTC",
        IsSimulated = true,
        DataLabel = "SIMULATED DATA - unit test series",
    };

    private static SourceFetchResult Fetch(string csv, string unit = "USD per barrel") =>
        Fetch(Encoding.UTF8.GetBytes(csv), unit);

    private static SourceFetchResult Fetch(byte[] bytes, string unit = "USD per barrel") =>
        new(
            "synthetic-wti",
            new InstrumentDescriptor("SYN-WTI-DAILY", "WTI Crude Oil (synthetic)", unit, "USD", "daily", "UTC"),
            bytes,
            "text/csv; charset=utf-8",
            "repo://samples/test.csv",
            "CC0-1.0 synthetic test",
            true,
            "SIMULATED DATA - unit test series",
            RetrievedAt);

    private static Instrument NewInstrument(string tenant = "public", string unit = "USD per barrel") =>
        Instrument.Create(
            Guid.NewGuid(), tenant, "synthetic-wti", "SYN-WTI-DAILY", "WTI Crude Oil (synthetic)", unit, "USD",
            "daily", "UTC", true, "SIMULATED DATA - unit test series", RetrievedAt);

    [Fact]
    public void Normalizer_maps_valid_rows_to_canonical_observations()
    {
        var csv = "observation_date,value\r\n2025-01-02,73.60\r\n2025-01-03,72.61\r\n";
        var snapshotId = Guid.NewGuid();
        var vintageId = Guid.NewGuid();

        var result = new SyntheticCsvNormalizer().Normalize(Fetch(csv), NewInstrument(), snapshotId, vintageId, RetrievedAt);

        Assert.Empty(result.QuarantinedRows);
        Assert.Equal(2, result.Observations.Count);
        var first = result.Observations[0];
        Assert.Equal(new DateTimeOffset(2025, 1, 2, 0, 0, 0, TimeSpan.Zero), first.ObservedAt);
        Assert.Equal(TimeSpan.Zero, first.ObservedAt.Offset);
        Assert.Equal(73.60m, first.Value);
        Assert.Equal(RetrievedAt, first.AvailableAt);
        Assert.Equal(vintageId, first.VintageId);
        Assert.Equal(snapshotId, first.SourceSnapshotId);
        Assert.Equal("public", first.TenantId);
    }

    [Fact]
    public void Normalizer_quarantines_invalid_rows_with_explicit_reasons()
    {
        var csv = string.Join(
            "\n",
            "observation_date,value",
            "not-a-date,70.00",
            "2025-01-06,abc",
            "2025-01-07,-5.00",
            "2025-01-08,70.1234567",
            "2025-01-09,70.00",
            "2025-01-09,71.00",
            "only-one-column",
            "2027-01-05,70.00",
            "2025-01-10,71.50");

        var result = new SyntheticCsvNormalizer().Normalize(
            Fetch(csv), NewInstrument(), Guid.NewGuid(), Guid.NewGuid(), RetrievedAt);

        Assert.Equal(2, result.Observations.Count);
        Assert.Equal([70.00m, 71.50m], result.Observations.Select(o => o.Value));
        Assert.Equal(7, result.QuarantinedRows.Count);

        var reasons = result.QuarantinedRows.Select(q => q.Reason).ToList();
        Assert.Contains("observation_date", reasons[0]);
        Assert.Contains("Invalid value", reasons[1]);
        Assert.Contains("positive", reasons[2]);
        Assert.Contains("6 decimal places", reasons[3]);
        Assert.Contains("Duplicate observation_date", reasons[4]);
        Assert.Contains("Malformed row", reasons[5]);
        Assert.Contains("availability time", reasons[6]);
        Assert.Equal([1, 2, 3, 4, 6, 7, 8], result.QuarantinedRows.Select(q => q.RowNumber!.Value));
    }

    [Fact]
    public void Normalizer_rejects_unit_mismatch_and_bad_payloads()
    {
        var csv = "observation_date,value\n2025-01-02,73.60\n";
        var normalizer = new SyntheticCsvNormalizer();

        var mismatch = Assert.Throws<ValidationException>(() =>
            normalizer.Normalize(Fetch(csv, unit: "USD per gallon"), NewInstrument(), Guid.NewGuid(), Guid.NewGuid(), RetrievedAt));
        Assert.Contains("mismatch", mismatch.Message);

        var unsupportedUnit = Assert.Throws<ValidationException>(() =>
            normalizer.Normalize(Fetch(csv, unit: "EUR per barrel"), NewInstrument(unit: "EUR per barrel"), Guid.NewGuid(), Guid.NewGuid(), RetrievedAt));
        Assert.Contains("Unsupported unit", unsupportedUnit.Message);

        var badHeader = Assert.Throws<ValidationException>(() =>
            normalizer.Normalize(Fetch("date,price\n2025-01-02,73.60\n"), NewInstrument(), Guid.NewGuid(), Guid.NewGuid(), RetrievedAt));
        Assert.Contains("header", badHeader.Message);

        var invalidUtf8 = Assert.Throws<ValidationException>(() =>
            normalizer.Normalize(Fetch([0xFF, 0xFE, 0x00]), NewInstrument(), Guid.NewGuid(), Guid.NewGuid(), RetrievedAt));
        Assert.Contains("UTF-8", invalidUtf8.Message);
    }

    [Fact]
    public async Task Adapter_reads_configured_file_and_preserves_provenance()
    {
        var workspace = Path.Combine(Path.GetTempPath(), "marketmind-adapter-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workspace);
        try
        {
            const string csv = "observation_date,value\n2025-01-02,73.60\n";
            await File.WriteAllTextAsync(Path.Combine(workspace, "sample.csv"), csv);
            var adapter = new SyntheticWtiSourceAdapter(
                SampleOptions(), maxSnapshotBytes: 1024, workspace, new FixedTimeProvider(RetrievedAt));

            var result = await adapter.FetchAsync(new SourceFetchRequest("synthetic-wti", ["SYN-WTI-DAILY"]), CancellationToken.None);

            Assert.Equal(Encoding.UTF8.GetBytes(csv), result.Content);
            Assert.Equal("repo://samples/synthetic-wti-daily.csv", result.SourceUrl);
            Assert.Equal("CC0-1.0 synthetic test data", result.LicenseNote);
            Assert.True(result.IsSimulated);
            Assert.Contains("SIMULATED", result.DataLabel);
            Assert.Equal(RetrievedAt, result.RetrievedAt);
            Assert.Equal("SYN-WTI-DAILY", result.Instrument.SourceSeriesId);
            Assert.Equal("USD per barrel", result.Instrument.Unit);
            Assert.Equal("USD", result.Instrument.Currency);
            Assert.Equal("daily", result.Instrument.Frequency);
            Assert.Equal("UTC", result.Instrument.Timezone);
        }
        finally
        {
            Directory.Delete(workspace, recursive: true);
        }
    }

    [Fact]
    public async Task Adapter_enforces_series_allowlist_size_cap_and_simulated_label()
    {
        var workspace = Path.Combine(Path.GetTempPath(), "marketmind-adapter-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workspace);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(workspace, "sample.csv"), "observation_date,value\n2025-01-02,73.60\n");

            var adapter = new SyntheticWtiSourceAdapter(SampleOptions(), 1024, workspace, new FixedTimeProvider(RetrievedAt));
            await Assert.ThrowsAsync<ValidationException>(() =>
                adapter.FetchAsync(new SourceFetchRequest("synthetic-wti", ["OTHER-SERIES"]), CancellationToken.None));

            var capped = new SyntheticWtiSourceAdapter(SampleOptions(), 10, workspace, new FixedTimeProvider(RetrievedAt));
            var capError = await Assert.ThrowsAsync<ValidationException>(() =>
                capped.FetchAsync(new SourceFetchRequest("synthetic-wti", ["SYN-WTI-DAILY"]), CancellationToken.None));
            Assert.Contains("size cap", capError.Message);

            var unlabeled = SampleOptions();
            unlabeled.DataLabel = "WTI daily prices";
            var labelError = await Assert.ThrowsAsync<ValidationException>(() =>
                new SyntheticWtiSourceAdapter(unlabeled, 1024, workspace, new FixedTimeProvider(RetrievedAt))
                    .FetchAsync(new SourceFetchRequest("synthetic-wti", ["SYN-WTI-DAILY"]), CancellationToken.None));
            Assert.Contains("SIMULATED", labelError.Message);

            var missingFile = SampleOptions();
            missingFile.FilePath = "does-not-exist.csv";
            await Assert.ThrowsAsync<ValidationException>(() =>
                new SyntheticWtiSourceAdapter(missingFile, 1024, workspace, new FixedTimeProvider(RetrievedAt))
                    .FetchAsync(new SourceFetchRequest("synthetic-wti", ["SYN-WTI-DAILY"]), CancellationToken.None));
        }
        finally
        {
            Directory.Delete(workspace, recursive: true);
        }
    }

    [Fact]
    public void Source_registry_rejects_unknown_sources_and_unsupported_series()
    {
        var adapter = new FakeSourceAdapter(Encoding.UTF8.GetBytes("x"), RetrievedAt);
        var registry = new SourceAdapterRegistry([adapter]);

        Assert.Equal(["synthetic-wti"], registry.SourceNames);
        registry.ValidateRequest("synthetic-wti", ["SYN-WTI-DAILY"]);

        Assert.Throws<ValidationException>(() => registry.ValidateRequest("https://evil.example/data.csv", ["SYN-WTI-DAILY"]));
        Assert.Throws<ValidationException>(() => registry.ValidateRequest("synthetic-wti", []));
        Assert.Throws<ValidationException>(() => registry.ValidateRequest("synthetic-wti", ["SYN-WTI-DAILY", "SYN-WTI-DAILY"]));
        Assert.Throws<ValidationException>(() => registry.ValidateRequest("synthetic-wti", ["UNKNOWN"]));
    }
}
