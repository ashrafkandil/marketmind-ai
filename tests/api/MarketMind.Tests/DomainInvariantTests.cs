using System.Text.Json;
using MarketMind.Application.Common;
using MarketMind.Application.Serialization;
using MarketMind.Domain.Analytics;
using MarketMind.Domain.Instruments;
using MarketMind.Domain.Observations;
using Xunit;

namespace MarketMind.Tests;

public sealed class DomainInvariantTests
{
    private static readonly DateTimeOffset RetrievedAt = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Deterministic_ids_are_stable_and_use_version_five_layout()
    {
        var first = DeterministicId.Create("instrument|public|synthetic-wti|SYN-WTI-DAILY");
        var second = DeterministicId.Create("instrument|public|synthetic-wti|SYN-WTI-DAILY");
        var other = DeterministicId.Create("instrument|public|synthetic-wti|OTHER");

        Assert.Equal(first, second);
        Assert.NotEqual(first, other);
        Assert.NotEqual(Guid.Empty, first);
        Assert.Equal('5', first.ToString("D")[14]);
    }

    [Fact]
    public void Observation_validates_decimal_scale_utc_midnight_and_availability()
    {
        var instrumentId = Guid.NewGuid();
        var vintageId = Guid.NewGuid();
        var snapshotId = Guid.NewGuid();
        var observedAt = new DateTimeOffset(2025, 1, 2, 0, 0, 0, TimeSpan.Zero);

        Assert.Throws<ArgumentException>(() =>
            Observation.Create("public", instrumentId, observedAt, vintageId, 70.1234567m, RetrievedAt, snapshotId));
        Assert.Throws<ArgumentException>(() =>
            Observation.Create("public", instrumentId, observedAt, vintageId, 0m, RetrievedAt, snapshotId));
        Assert.Throws<ArgumentException>(() =>
            Observation.Create("public", instrumentId, new DateTimeOffset(2025, 1, 2, 0, 0, 1, TimeSpan.Zero), vintageId, 70m, RetrievedAt, snapshotId));
        Assert.Throws<ArgumentException>(() =>
            Observation.Create("public", instrumentId, observedAt, vintageId, 70m, observedAt.AddHours(-1), snapshotId));
        Assert.Throws<ArgumentException>(() =>
            Observation.Create("public", instrumentId, observedAt, Guid.Empty, 70m, RetrievedAt, snapshotId));

        // 02:00 at +02:00 is midnight UTC and is accepted, normalized to offset zero.
        var withOffset = new DateTimeOffset(2025, 1, 2, 2, 0, 0, TimeSpan.FromHours(2));
        var observation = Observation.Create("public", instrumentId, withOffset, vintageId, 70m, RetrievedAt, snapshotId);
        Assert.Equal(observedAt, observation.ObservedAt);
        Assert.Equal(TimeSpan.Zero, observation.ObservedAt.Offset);
        Assert.Equal(TimeSpan.Zero, observation.AvailableAt.Offset);
    }

    [Fact]
    public void Instrument_validates_units_metadata_and_increments_row_version()
    {
        Assert.Throws<ArgumentException>(() => Instrument.Create(
            Guid.NewGuid(), "public", "synthetic-wti", "SERIES", "WTI", "USD per barrel", "usd", "daily", "UTC", true, "SIMULATED DATA", RetrievedAt));
        Assert.Throws<ArgumentException>(() => Instrument.Create(
            Guid.NewGuid(), "public", "synthetic-wti", "SERIES", "WTI", "USD per barrel", "USD", "weekly", "UTC", true, "SIMULATED DATA", RetrievedAt));
        Assert.Throws<ArgumentException>(() => Instrument.Create(
            Guid.NewGuid(), "public", "synthetic-wti", "SERIES", "WTI", "USD per barrel", "USD", "daily", "UTC", true, " ", RetrievedAt));

        var instrument = Instrument.Create(
            Guid.NewGuid(), "public", "synthetic-wti", "SERIES", "WTI", "USD per barrel", "USD", "daily", "UTC", true, "SIMULATED DATA", RetrievedAt);
        Assert.Equal(0, instrument.RowVersion);
        instrument.UpdateMetadata("WTI Crude Oil v2", "USD per barrel", "USD", "daily", "UTC", true, "SIMULATED DATA");
        Assert.Equal(1, instrument.RowVersion);
    }

    [Fact]
    public void Source_snapshot_validates_checksum_and_allows_null_license_note()
    {
        Assert.Throws<ArgumentException>(() => SourceSnapshot.Create(
            Guid.NewGuid(), "public", "synthetic-wti", "repo://sample.csv", RetrievedAt, "NOT-A-CHECKSUM", "text/csv", 10, "sha256/x.bin", null, true));

        var checksum = Sha256Hex.Compute([1, 2, 3]);
        var snapshot = SourceSnapshot.Create(
            Guid.NewGuid(), "public", "synthetic-wti", "repo://sample.csv", RetrievedAt, checksum, "text/csv", 3, "sha256/x.bin", null, true);
        Assert.Null(snapshot.LicenseNote);
        Assert.Equal(checksum, snapshot.ChecksumSha256);
        Assert.Equal(3, snapshot.ByteSize);
    }

    [Fact]
    public void Analysis_and_anomaly_validate_scores_and_counts()
    {
        var runId = Guid.NewGuid();
        var instrumentId = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => AnalysisRun.Create(
            runId, "public", instrumentId, "m", "v1", "{}", RetrievedAt, RetrievedAt, 10, 11, "{}", "SIMULATED DATA"));
        Assert.Throws<ArgumentException>(() => Anomaly.Create(
            Guid.NewGuid(), "public", runId, instrumentId, new DateTimeOffset(2025, 1, 2, 0, 0, 0, TimeSpan.Zero),
            "m", 3.5, 3.5, "v1", "not strictly above threshold"));
        Assert.Throws<ArgumentException>(() => Anomaly.Create(
            Guid.NewGuid(), "public", runId, instrumentId, new DateTimeOffset(2025, 1, 2, 0, 0, 0, TimeSpan.Zero),
            "m", double.NaN, 3.5, "v1", "NaN"));
    }

    [Fact]
    public void Decimal_string_converter_preserves_exact_decimal_values()
    {
        const decimal value = 1234567890.123456m;
        var json = JsonSerializer.Serialize(value, AnalyticsJson.Options);
        Assert.Equal("\"1234567890.123456\"", json);
        Assert.Equal(value, JsonSerializer.Deserialize<decimal>(json, AnalyticsJson.Options));
        Assert.Equal(value, JsonSerializer.Deserialize<decimal>("1234567890.123456", AnalyticsJson.Options));
    }
}
