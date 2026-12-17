using System.Text;
using MarketMind.Application.Common;
using MarketMind.Application.Contracts.Analytics;
using MarketMind.Application.Contracts.Ingestion;
using MarketMind.Application.Contracts.Persistence;
using MarketMind.Application.UseCases.Ingestion;
using MarketMind.Domain.Ingestion;
using MarketMind.Infrastructure.Ingestion;
using MarketMind.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace MarketMind.Tests;

public sealed class IngestionProcessorTests
{
    private static readonly DateTimeOffset RetrievedAt = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    internal sealed class Harness
    {
        public const string DefaultCsv =
            "observation_date,value\n" +
            "2025-01-02,73.60\n" +
            "2025-01-03,72.61\n" +
            "bad-row,70.00\n" +
            "2025-01-06,72.41\n";

        public Harness(string csv = DefaultCsv, string adapterUnit = "USD per barrel")
        {
            Time = new FixedTimeProvider(RetrievedAt);
            Adapter = new FakeSourceAdapter(Encoding.UTF8.GetBytes(csv), RetrievedAt, adapterUnit);
            Analytics.Responder = BuildResponse;
            Processor = new IngestionProcessor(
                new SourceAdapterRegistry([Adapter]),
                new SourceNormalizerRegistry([new SyntheticCsvNormalizer()]),
                Snapshots,
                Storage,
                Instruments,
                Observations,
                Runs,
                AnalysisRuns,
                Analytics,
                new NoOpUnitOfWork(),
                new FixedTenantContext("public"),
                Time,
                new AnalyticsDefaults(20, 60, 3.5, 30),
                NullLogger<IngestionProcessor>.Instance);
        }

        public FixedTimeProvider Time { get; }

        public FakeSourceAdapter Adapter { get; }

        public InMemoryRawSnapshotStorage Storage { get; } = new();

        public InMemoryInstrumentRepository Instruments { get; } = new();

        public InMemoryObservationStore Observations { get; } = new();

        public InMemorySourceSnapshotStore Snapshots { get; } = new();

        public InMemoryIngestionRunRepository Runs { get; } = new();

        public InMemoryAnalysisRunRepository AnalysisRuns { get; } = new();

        public FakeAnalyticsClient Analytics { get; } = new();

        public IngestionProcessor Processor { get; }

        public async Task<Guid> QueueRunAsync(string source = "synthetic-wti", string[]? seriesIds = null)
        {
            var runId = Guid.NewGuid();
            var run = IngestionRun.CreateQueued(
                runId, "public", source, seriesIds ?? ["SYN-WTI-DAILY"], Time.UtcNow.AddMinutes(-1));
            await Runs.AddAsync(run, CancellationToken.None);
            return runId;
        }

        public static RollingAnalyticsResponse BuildResponse(RollingAnalyticsRequest request)
        {
            var points = request.Observations
                .Select(o => new RollingAnalyticsPoint(o.ObservedAt, null, null, null, null, null, null, null, null, "insufficient-history", null, false, false, 1, 0))
                .ToList();
            var last = request.Observations[^1].ObservedAt;
            var anomalies = new List<RollingAnomaly>
            {
                new(last, last.ToString("yyyy-MM-dd"), 9.2, request.Parameters.Threshold, "Synthetic spike detected."),
            };
            return new RollingAnalyticsResponse(
                request.Method,
                AnalyticsMethod.ModelVersion,
                request.Parameters,
                request.Observations.Count,
                [],
                points,
                anomalies);
        }
    }

    [Fact]
    public async Task Process_ingests_persists_provenance_observations_and_analysis()
    {
        var harness = new Harness();
        var runId = await harness.QueueRunAsync();

        await harness.Processor.ProcessAsync(new IngestionJob(runId, "synthetic-wti", ["SYN-WTI-DAILY"]), CancellationToken.None);

        var run = await harness.Runs.GetByIdAsync(runId, CancellationToken.None);
        Assert.NotNull(run);
        Assert.Equal(IngestionRunStatus.Succeeded, run!.Status);
        Assert.Equal(3, run.InsertedCount);
        Assert.Equal(0, run.UpdatedCount);
        Assert.Equal(0, run.UnchangedCount);
        Assert.Equal(1, run.QuarantinedCount);
        Assert.Equal("succeeded", run.AnalysisStatus);
        Assert.NotNull(run.AnalysisRunId);
        Assert.NotNull(run.SnapshotId);
        Assert.NotNull(run.InstrumentId);
        Assert.Null(run.ErrorMessage);

        var expectedChecksum = Sha256Hex.Compute(Encoding.UTF8.GetBytes(Harness.DefaultCsv));
        var snapshot = Assert.Single(harness.Snapshots.Items);
        Assert.Equal(run.SnapshotId, snapshot.Id);
        Assert.Equal(expectedChecksum, snapshot.ChecksumSha256);
        Assert.Equal(RetrievedAt, snapshot.RetrievedAt);
        Assert.Equal("repo://samples/test.csv", snapshot.SourceUrl);
        Assert.Equal("CC0-1.0 synthetic test", snapshot.LicenseNote);
        Assert.True(snapshot.IsSimulated);
        Assert.Equal(Harness.DefaultCsv.Length, snapshot.ByteSize);
        Assert.Single(harness.Storage.Objects);
        Assert.Equal(1, harness.Storage.SaveCalls);
        Assert.Equal($"sha256/{snapshot.ChecksumSha256[..2]}/{snapshot.ChecksumSha256}.bin", snapshot.StoragePath);

        var instrument = Assert.Single(harness.Instruments.All);
        Assert.Equal(run.InstrumentId, instrument.Id);
        Assert.True(instrument.IsSimulated);
        Assert.Contains("SIMULATED", instrument.DataLabel);
        Assert.Equal("USD per barrel", instrument.Unit);
        Assert.Equal("public", instrument.TenantId);

        Assert.Equal(3, harness.Observations.All.Count);
        Assert.All(harness.Observations.All, o => Assert.Equal(RetrievedAt, o.AvailableAt));

        var quarantine = await harness.Runs.GetQuarantineRowsAsync(runId, CancellationToken.None);
        var quarantinedRow = Assert.Single(quarantine);
        Assert.Equal(3, quarantinedRow.RowNumber);
        Assert.Equal("bad-row,70.00", quarantinedRow.RawRow);
        Assert.Contains("observation_date", quarantinedRow.Reason);

        var request = harness.Analytics.LastRequest;
        Assert.NotNull(request);
        Assert.Equal(instrument.Id.ToString("D"), request!.InstrumentId);
        Assert.Equal(AnalyticsMethod.RobustZScoreMadReturns, request.Method);
        Assert.Equal("daily", request.Frequency);
        Assert.Equal([73.60m, 72.61m, 72.41m], request.Observations.Select(o => o.Value));
        Assert.Equal(3, request.Observations.Count);

        var analysisRun = Assert.Single(harness.AnalysisRuns.Runs);
        Assert.Equal(run.AnalysisRunId!.Value, analysisRun.Id);
        Assert.Equal(instrument.Id, analysisRun.InstrumentId);
        Assert.Equal(instrument.DataLabel, analysisRun.DataLabel);
        Assert.Equal(3, analysisRun.ObservationCount);
        Assert.Equal(1, analysisRun.AnomalyCount);
        Assert.Equal(AnalyticsMethod.ModelVersion, analysisRun.ModelVersion);
        Assert.Contains("\"minBaselineObservations\":30", analysisRun.ParametersJson);
        Assert.Contains("Synthetic spike detected.", analysisRun.ResultJson);

        var anomaly = Assert.Single(harness.AnalysisRuns.Anomalies);
        Assert.Equal(analysisRun.Id, anomaly.AnalysisRunId);
        Assert.Equal(new DateTimeOffset(2025, 1, 6, 0, 0, 0, TimeSpan.Zero), anomaly.ObservedAt);
        Assert.Equal(9.2, anomaly.Score);
        Assert.Equal(3.5, anomaly.Threshold);
        Assert.Equal(AnalyticsMethod.RobustZScoreMadReturns, anomaly.Method);
        Assert.Equal("Synthetic spike detected.", anomaly.Explanation);
    }

    [Fact]
    public async Task Second_identical_run_is_idempotent_and_reuses_snapshot_and_instrument()
    {
        var harness = new Harness();
        var firstRunId = await harness.QueueRunAsync();
        await harness.Processor.ProcessAsync(new IngestionJob(firstRunId, "synthetic-wti", ["SYN-WTI-DAILY"]), CancellationToken.None);

        harness.Time.UtcNow = RetrievedAt.AddHours(1);
        var secondRunId = await harness.QueueRunAsync();
        await harness.Processor.ProcessAsync(new IngestionJob(secondRunId, "synthetic-wti", ["SYN-WTI-DAILY"]), CancellationToken.None);

        var firstRun = await harness.Runs.GetByIdAsync(firstRunId, CancellationToken.None);
        var secondRun = await harness.Runs.GetByIdAsync(secondRunId, CancellationToken.None);
        Assert.Equal(IngestionRunStatus.Succeeded, secondRun!.Status);
        Assert.Equal(0, secondRun.InsertedCount);
        Assert.Equal(0, secondRun.UpdatedCount);
        Assert.Equal(3, secondRun.UnchangedCount);
        Assert.Equal(1, secondRun.QuarantinedCount);
        Assert.Equal(firstRun!.SnapshotId, secondRun.SnapshotId);
        Assert.Equal(firstRun.InstrumentId, secondRun.InstrumentId);
        Assert.Equal("succeeded", secondRun.AnalysisStatus);

        Assert.Single(harness.Snapshots.Items);
        Assert.Single(harness.Instruments.All);
        Assert.Equal(3, harness.Observations.All.Count);
        Assert.Equal(1, harness.Storage.SaveCalls);
        Assert.All(harness.Observations.All, o => Assert.Equal(RetrievedAt, o.AvailableAt));
        Assert.Equal(2, harness.AnalysisRuns.Runs.Count);
        Assert.NotEqual(firstRun.AnalysisRunId, secondRun.AnalysisRunId);
    }

    [Fact]
    public async Task Analytics_failure_marks_analysis_failed_but_keeps_persisted_data()
    {
        var harness = new Harness();
        harness.Analytics.Failure = new AnalyticsServiceException("Analytics service returned HTTP 503.");
        var runId = await harness.QueueRunAsync();

        await harness.Processor.ProcessAsync(new IngestionJob(runId, "synthetic-wti", ["SYN-WTI-DAILY"]), CancellationToken.None);

        var run = await harness.Runs.GetByIdAsync(runId, CancellationToken.None);
        Assert.Equal(IngestionRunStatus.Succeeded, run!.Status);
        Assert.Equal("failed", run.AnalysisStatus);
        Assert.Null(run.AnalysisRunId);
        Assert.Contains("Analysis failed", run.ErrorMessage);
        Assert.Equal(3, harness.Observations.All.Count);
        Assert.Single(harness.Snapshots.Items);
        Assert.Empty(harness.AnalysisRuns.Runs);
    }

    [Fact]
    public async Task Unsupported_unit_fails_the_run_without_persisting_data()
    {
        var harness = new Harness(adapterUnit: "USD per gallon");
        var runId = await harness.QueueRunAsync();

        await harness.Processor.ProcessAsync(new IngestionJob(runId, "synthetic-wti", ["SYN-WTI-DAILY"]), CancellationToken.None);

        var run = await harness.Runs.GetByIdAsync(runId, CancellationToken.None);
        Assert.Equal(IngestionRunStatus.Failed, run!.Status);
        Assert.Contains("Ingestion failed", run.ErrorMessage);
        Assert.Contains("Unsupported unit", run.ErrorMessage);
        Assert.Empty(harness.Observations.All);
        Assert.Empty(harness.Snapshots.Items);
        Assert.Empty(harness.AnalysisRuns.Runs);
    }

    [Fact]
    public async Task Unknown_source_fails_the_run()
    {
        var harness = new Harness();
        var runId = await harness.QueueRunAsync(source: "unknown-source", seriesIds: ["X"]);

        await harness.Processor.ProcessAsync(new IngestionJob(runId, "unknown-source", ["X"]), CancellationToken.None);

        var run = await harness.Runs.GetByIdAsync(runId, CancellationToken.None);
        Assert.Equal(IngestionRunStatus.Failed, run!.Status);
        Assert.Contains("allowlist", run.ErrorMessage);
        Assert.Null(run.AnalysisStatus);
        Assert.Empty(harness.Observations.All);
    }

    [Fact]
    public async Task Inconsistent_analytics_response_is_rejected_and_analysis_marked_failed()
    {
        var harness = new Harness();
        harness.Analytics.Responder = request => Harness.BuildResponse(request) with
        {
            ObservationCount = request.Observations.Count + 1,
        };
        var runId = await harness.QueueRunAsync();

        await harness.Processor.ProcessAsync(new IngestionJob(runId, "synthetic-wti", ["SYN-WTI-DAILY"]), CancellationToken.None);

        var run = await harness.Runs.GetByIdAsync(runId, CancellationToken.None);
        Assert.Equal(IngestionRunStatus.Succeeded, run!.Status);
        Assert.Equal("failed", run.AnalysisStatus);
        Assert.Contains("inconsistent counts", run.ErrorMessage);
        Assert.Empty(harness.AnalysisRuns.Runs);
    }
}
