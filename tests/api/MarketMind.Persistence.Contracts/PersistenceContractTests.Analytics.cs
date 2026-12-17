using System.Text.Json;
using MarketMind.Application.Common;
using MarketMind.Application.Contracts.Persistence;
using MarketMind.Domain.Analytics;
using MarketMind.Domain.Ingestion;
using Xunit;

namespace MarketMind.Persistence.Contracts;

public abstract partial class PersistenceContractTests
{
    [ContractFact]
    public async Task Analysis_run_and_anomalies_round_trip_and_latest_run_wins()
    {
        var tenant = NewTenant();
        await using var session = await OpenSessionAsync(tenant);
        var (instrument, _) = await SeedInstrumentAndSnapshotAsync(session, "ANALYSIS");
        var repository = session.Get<IAnalysisRunRepository>();
        const string method = "robust-zscore-mad-returns-v1";

        var olderRun = AnalysisRun.Create(
            Guid.NewGuid(), tenant, instrument.Id, method, "rolling-mad-v1.0.0",
            "{\"rollingWindow\":20,\"threshold\":3.5}",
            Utc(2026, 2, 1, 10), Utc(2026, 2, 1, 9), 10, 0, "{\"points\":[]}", "SIMULATED DATA - test");
        await repository.AddAsync(olderRun, [], CancellationToken.None);

        var newerRun = AnalysisRun.Create(
            Guid.NewGuid(), tenant, instrument.Id, method, "rolling-mad-v1.0.0",
            "{\"rollingWindow\":20,\"baselineWindow\":60,\"threshold\":3.5,\"minBaselineObservations\":30}",
            Utc(2026, 2, 2, 10), Utc(2026, 2, 2, 9), 509, 2,
            "{\"method\":\"robust-zscore-mad-returns-v1\",\"anomalies\":[{\"date\":\"2026-06-17\"}]}",
            "SIMULATED DATA - test");
        var laterAnomaly = Anomaly.Create(
            Guid.NewGuid(), tenant, newerRun.Id, instrument.Id, UtcDate(2026, 6, 17), method, 22.4, 3.5, "rolling-mad-v1.0.0",
            "Daily log return is far from the trailing median.");
        var earlierAnomaly = Anomaly.Create(
            Guid.NewGuid(), tenant, newerRun.Id, instrument.Id, UtcDate(2026, 3, 4), method, -6.1, 3.5, "rolling-mad-v1.0.0",
            "Second synthetic anomaly for ordering.");
        await repository.AddAsync(newerRun, [laterAnomaly, earlierAnomaly], CancellationToken.None);

        var bundle = await repository.GetLatestAsync(instrument.Id, method, CancellationToken.None);
        Assert.NotNull(bundle);
        Assert.Equal(newerRun.Id, bundle!.Run.Id);
        Assert.Equal(509, bundle.Run.ObservationCount);
        Assert.Equal(2, bundle.Run.AnomalyCount);
        Assert.Equal(Utc(2026, 2,2, 9), bundle.Run.InputCutoff);
        Assert.Equal(Utc(2026, 2, 2, 10), bundle.Run.ComputedAt);
        // jsonb preserves the JSON value, not the original key order or whitespace.
        using var parametersDocument = JsonDocument.Parse(bundle.Run.ParametersJson);
        Assert.Equal(30, parametersDocument.RootElement.GetProperty("minBaselineObservations").GetInt32());
        Assert.Equal(20, parametersDocument.RootElement.GetProperty("rollingWindow").GetInt32());
        using var resultDocument = JsonDocument.Parse(bundle.Run.ResultJson);
        Assert.Equal(
            "2026-06-17",
            resultDocument.RootElement.GetProperty("anomalies")[0].GetProperty("date").GetString());
        Assert.Equal(2, bundle.Anomalies.Count);
        Assert.Equal(UtcDate(2026, 3, 4), bundle.Anomalies[0].ObservedAt);
        Assert.Equal(UtcDate(2026, 6, 17), bundle.Anomalies[1].ObservedAt);
        Assert.Equal(22.4, bundle.Anomalies[1].Score);
        Assert.Equal(3.5, bundle.Anomalies[1].Threshold);
        Assert.Equal(method, bundle.Anomalies[1].Method);
        Assert.Equal("rolling-mad-v1.0.0", bundle.Anomalies[1].ModelVersion);

        Assert.Null(await repository.GetLatestAsync(instrument.Id, "another-method", CancellationToken.None));
        await Assert.ThrowsAsync<DuplicateEntityException>(() => repository.AddAsync(newerRun, [], CancellationToken.None));
    }

    [ContractFact]
    public async Task Time_series_analytics_uses_utc_buckets_as_of_and_omits_missing_buckets()
    {
        var tenant = NewTenant();
        await using var session = await OpenSessionAsync(tenant);
        var (instrument, snapshot1) = await SeedInstrumentAndSnapshotAsync(session, "BUCKETS", Utc(2026, 1, 31));
        var snapshot2 = NewSnapshot(tenant, $"buckets-2-{tenant}", Utc(2026, 2, 1));
        var snapshot3 = NewSnapshot(tenant, $"buckets-3-{tenant}", Utc(2026, 2, 3));
        var snapshotStore = session.Get<ISourceSnapshotStore>();
        await snapshotStore.AddAsync(snapshot2, CancellationToken.None);
        await snapshotStore.AddAsync(snapshot3, CancellationToken.None);

        var store = session.Get<IObservationStore>();
        var v1 = Guid.NewGuid();
        var v2 = Guid.NewGuid();
        var v3 = Guid.NewGuid();
        var rows = new List<Domain.Observations.Observation>
        {
            NewObservation(tenant, instrument.Id, snapshot1.Id, UtcDate(2026, 1, 5), v1, 70m, Utc(2026, 1, 31)),
            NewObservation(tenant, instrument.Id, snapshot1.Id, UtcDate(2026, 1, 6), v1, 71m, Utc(2026, 1, 31)),
            NewObservation(tenant, instrument.Id, snapshot1.Id, UtcDate(2026, 1, 9), v1, 72m, Utc(2026, 1, 31)),
            NewObservation(tenant, instrument.Id, snapshot1.Id, UtcDate(2026, 1, 12), v1, 73m, Utc(2026, 1, 31)),
            NewObservation(tenant, instrument.Id, snapshot1.Id, UtcDate(2026, 1, 13), v1, 74m, Utc(2026, 1, 31)),
            NewObservation(tenant, instrument.Id, snapshot2.Id, UtcDate(2026, 1, 9), v2, 80m, Utc(2026, 2, 1)),
            NewObservation(tenant, instrument.Id, snapshot3.Id, UtcDate(2026, 2, 2), v3, 75m, Utc(2026, 2, 3)),
        };
        await store.UpsertBatchAsync(rows, CancellationToken.None);

        var analytics = session.Get<ITimeSeriesAnalytics>();

        // As of Jan 31: revision (Feb 1) and February observation (Feb 3) are not visible.
        var weeklyJan31 = await analytics.AggregateAsOfAsync(
            new TimeSeriesAggregationQuery(instrument.Id, null, null, Utc(2026, 1, 31, 12), TimeBucketFrequency.Weekly),
            CancellationToken.None);
        Assert.Equal(2, weeklyJan31.Count);
        Assert.Equal(new DateTimeOffset(2026, 1, 5, 0, 0, 0, TimeSpan.Zero), weeklyJan31[0].BucketStart);
        Assert.Equal(72m, weeklyJan31[0].ClosingValue);
        Assert.Equal(3, weeklyJan31[0].ObservationCount);
        Assert.Equal(Utc(2026, 1, 31), weeklyJan31[0].LatestAvailableAt);
        Assert.Equal(v1, weeklyJan31[0].ClosingVintageId);
        Assert.Equal(new DateTimeOffset(2026, 1, 12, 0, 0, 0, TimeSpan.Zero), weeklyJan31[1].BucketStart);
        Assert.Equal(74m, weeklyJan31[1].ClosingValue);
        Assert.Equal(2, weeklyJan31[1].ObservationCount);

        // As of Feb 1: the Jan 9 revision becomes the closing value of the Jan 5 week.
        var weeklyFeb1 = await analytics.AggregateAsOfAsync(
            new TimeSeriesAggregationQuery(instrument.Id, null, null, Utc(2026, 2, 1), TimeBucketFrequency.Weekly),
            CancellationToken.None);
        Assert.Equal(2, weeklyFeb1.Count);
        Assert.Equal(80m, weeklyFeb1[0].ClosingValue);
        Assert.Equal(3, weeklyFeb1[0].ObservationCount);
        Assert.Equal(Utc(2026, 2, 1), weeklyFeb1[0].LatestAvailableAt);
        Assert.Equal(v2, weeklyFeb1[0].ClosingVintageId);

        // As of Feb 3: week of Feb 2 appears; missing weeks (Jan 19, Jan 26) are omitted.
        var weeklyFeb3 = await analytics.AggregateAsOfAsync(
            new TimeSeriesAggregationQuery(instrument.Id, null, null, Utc(2026, 2, 3), TimeBucketFrequency.Weekly),
            CancellationToken.None);
        Assert.Equal(
            [new DateTimeOffset(2026, 1, 5, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 1, 12, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 2, 2, 0, 0, 0, TimeSpan.Zero)],
            weeklyFeb3.Select(b => b.BucketStart));
        Assert.Equal([80m, 74m, 75m], weeklyFeb3.Select(b => b.ClosingValue));

        var monthly = await analytics.AggregateAsOfAsync(
            new TimeSeriesAggregationQuery(instrument.Id, null, null, Utc(2026, 2, 3), TimeBucketFrequency.Monthly),
            CancellationToken.None);
        Assert.Equal(
            [new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero)],
            monthly.Select(b => b.BucketStart));
        Assert.Equal([74m, 75m], monthly.Select(b => b.ClosingValue));
        Assert.Equal([5, 1], monthly.Select(b => b.ObservationCount));

        var daily = await analytics.AggregateAsOfAsync(
            new TimeSeriesAggregationQuery(instrument.Id, null, null, Utc(2026, 2, 3), TimeBucketFrequency.Daily),
            CancellationToken.None);
        Assert.Equal(6, daily.Count);
        Assert.Equal(80m, daily[2].ClosingValue);

        var ranged = await analytics.AggregateAsOfAsync(
            new TimeSeriesAggregationQuery(instrument.Id, UtcDate(2026, 1, 12), UtcDate(2026, 1, 31), Utc(2026, 2, 1), TimeBucketFrequency.Weekly),
            CancellationToken.None);
        Assert.Single(ranged);
        Assert.Equal(new DateTimeOffset(2026, 1, 12, 0, 0, 0, TimeSpan.Zero), ranged[0].BucketStart);
        Assert.Equal(74m, ranged[0].ClosingValue);
        Assert.Equal(2, ranged[0].ObservationCount);
    }

    [ContractFact]
    public async Task Ingestion_runs_and_quarantine_rows_round_trip()
    {
        var tenant = NewTenant();
        await using var session = await OpenSessionAsync(tenant);
        var (instrument, snapshot) = await SeedInstrumentAndSnapshotAsync(session, "RUNS");
        var runs = session.Get<IIngestionRunRepository>();

        var run = IngestionRun.CreateQueued(Guid.NewGuid(), tenant, "synthetic-wti", ["SYN-WTI-DAILY"], Utc(2026, 2, 1, 10));
        await runs.AddAsync(run, CancellationToken.None);

        var loaded = await runs.GetByIdAsync(run.Id, CancellationToken.None);
        Assert.NotNull(loaded);
        Assert.Equal(IngestionRunStatus.Queued, loaded!.Status);
        Assert.Equal(["SYN-WTI-DAILY"], loaded.GetRequestedSeriesIds());
        Assert.Null(loaded.StartedAt);
        Assert.Null(loaded.CompletedAt);
        Assert.Null(loaded.ErrorMessage);
        Assert.Null(loaded.SnapshotId);

        loaded.MarkRunning(Utc(2026, 2, 1, 10, 1));
        await runs.UpdateAsync(loaded, CancellationToken.None);

        loaded.RecordIngestion(snapshot.Id, instrument.Id, inserted: 10, updated: 2, unchanged: 3, quarantined: 1);
        await runs.UpdateAsync(loaded, CancellationToken.None);

        var rows = new List<QuarantineRow>
        {
            QuarantineRow.Create(tenant, run.Id, 4, "2025-13-40,70.00", "Invalid observation_date.", Utc(2026, 2, 1, 10, 2)),
            QuarantineRow.Create(tenant, run.Id, 9, "2025-01-09,abc", "Invalid value.", Utc(2026, 2, 1, 10, 2)),
        };
        await runs.AddQuarantineRowsAsync(rows, CancellationToken.None);

        loaded.SetAnalysisResult(Utc(2026, 2, 1, 10, 3), "succeeded", Guid.NewGuid(), null);
        loaded.MarkSucceeded(Utc(2026, 2, 1, 10, 3));
        await runs.UpdateAsync(loaded, CancellationToken.None);

        var final = await runs.GetByIdAsync(run.Id, CancellationToken.None);
        Assert.NotNull(final);
        Assert.Equal(IngestionRunStatus.Succeeded, final!.Status);
        Assert.Equal(snapshot.Id, final.SnapshotId);
        Assert.Equal(instrument.Id, final.InstrumentId);
        Assert.Equal(10, final.InsertedCount);
        Assert.Equal(2, final.UpdatedCount);
        Assert.Equal(3, final.UnchangedCount);
        Assert.Equal(1, final.QuarantinedCount);
        Assert.Equal("succeeded", final.AnalysisStatus);
        Assert.NotNull(final.AnalysisRunId);
        Assert.Null(final.ErrorMessage);
        Assert.Equal(Utc(2026, 2, 1, 10, 3), final.CompletedAt);

        var quarantine = await runs.GetQuarantineRowsAsync(run.Id, CancellationToken.None);
        Assert.Equal(2, quarantine.Count);
        Assert.Equal(4, quarantine[0].RowNumber);
        Assert.Equal("2025-13-40,70.00", quarantine[0].RawRow);
        Assert.Contains("observation_date", quarantine[0].Reason);
        Assert.Equal("Invalid value.", quarantine[1].Reason);

        var recent = await runs.ListRecentAsync(5, CancellationToken.None);
        Assert.Contains(recent, r => r.Id == run.Id);
    }
}
