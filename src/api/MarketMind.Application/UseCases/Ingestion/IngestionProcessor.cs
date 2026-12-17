using System.Text.Json;
using MarketMind.Application.Common;
using MarketMind.Application.Contracts.Analytics;
using MarketMind.Application.Contracts.Ingestion;
using MarketMind.Application.Contracts.Persistence;
using MarketMind.Application.Contracts.Storage;
using MarketMind.Application.Serialization;
using MarketMind.Domain.Analytics;
using MarketMind.Domain.Ingestion;
using MarketMind.Domain.Instruments;
using MarketMind.Domain.Observations;
using Microsoft.Extensions.Logging;

namespace MarketMind.Application.UseCases.Ingestion;

/// <summary>
/// Runs one ingestion job: fetch raw snapshot from an allowlisted adapter,
/// persist provenance and vintage-aware observations, then request analytics
/// from the Python service and persist the immutable analysis run.
/// </summary>
public sealed class IngestionProcessor
{
    private readonly ISourceAdapterRegistry _adapters;
    private readonly ISourceNormalizerRegistry _normalizers;
    private readonly ISourceSnapshotStore _snapshots;
    private readonly IRawSnapshotStorage _blobStorage;
    private readonly IInstrumentRepository _instruments;
    private readonly IObservationStore _observations;
    private readonly IIngestionRunRepository _runs;
    private readonly IAnalysisRunRepository _analysisRuns;
    private readonly ITimeSeriesAnalyticsClient _analyticsClient;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ITenantContext _tenant;
    private readonly TimeProvider _timeProvider;
    private readonly AnalyticsDefaults _analyticsDefaults;
    private readonly ILogger<IngestionProcessor> _logger;

    public IngestionProcessor(
        ISourceAdapterRegistry adapters,
        ISourceNormalizerRegistry normalizers,
        ISourceSnapshotStore snapshots,
        IRawSnapshotStorage blobStorage,
        IInstrumentRepository instruments,
        IObservationStore observations,
        IIngestionRunRepository runs,
        IAnalysisRunRepository analysisRuns,
        ITimeSeriesAnalyticsClient analyticsClient,
        IUnitOfWork unitOfWork,
        ITenantContext tenant,
        TimeProvider timeProvider,
        AnalyticsDefaults analyticsDefaults,
        ILogger<IngestionProcessor> logger)
    {
        _adapters = adapters;
        _normalizers = normalizers;
        _snapshots = snapshots;
        _blobStorage = blobStorage;
        _instruments = instruments;
        _observations = observations;
        _runs = runs;
        _analysisRuns = analysisRuns;
        _analyticsClient = analyticsClient;
        _unitOfWork = unitOfWork;
        _tenant = tenant;
        _timeProvider = timeProvider;
        _analyticsDefaults = analyticsDefaults;
        _logger = logger;
    }

    public async Task ProcessAsync(IngestionJob job, CancellationToken cancellationToken)
    {
        var tenantId = _tenant.TenantId;
        var run = await _runs.GetByIdAsync(job.RunId, cancellationToken);
        if (run is null)
        {
            _logger.LogWarning("Ingestion run {RunId} was not found; skipping.", job.RunId);
            return;
        }

        run.MarkRunning(_timeProvider.GetUtcNow());
        await _runs.UpdateAsync(run, cancellationToken);

        Instrument? instrument;
        try
        {
            instrument = await IngestAsync(job, run, tenantId, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ingestion run {RunId} failed.", job.RunId);
            run.MarkFailed(_timeProvider.GetUtcNow(), $"Ingestion failed: {ex.Message}");
            await _runs.UpdateAsync(run, CancellationToken.None);
            return;
        }

        if (instrument is null)
        {
            return;
        }

        try
        {
            await AnalyzeAsync(run, instrument, tenantId, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Analytics for ingestion run {RunId} failed.", job.RunId);
            var failedAt = _timeProvider.GetUtcNow();
            run.SetAnalysisResult(failedAt, "failed", null, $"Analysis failed: {ex.Message}");
            run.MarkSucceeded(failedAt);
            await _runs.UpdateAsync(run, CancellationToken.None);
        }
    }

    private async Task<Instrument?> IngestAsync(
        IngestionJob job,
        IngestionRun run,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var adapter = _adapters.Get(job.SourceName);
        var fetch = await adapter.FetchAsync(new SourceFetchRequest(job.SourceName, job.SeriesIds), cancellationToken);

        var checksum = Sha256Hex.Compute(fetch.Content);
        var existingSnapshot = await _snapshots.GetByChecksumAsync(fetch.SourceName, checksum, cancellationToken);

        var snapshotId = existingSnapshot?.Id ?? DeterministicId.Create($"snapshot|{tenantId}|{fetch.SourceName}|{checksum}");
        var availableAt = existingSnapshot?.RetrievedAt ?? fetch.RetrievedAt.ToUniversalTime();

        SourceSnapshot? newSnapshot = null;
        if (existingSnapshot is null)
        {
            var storagePath = await _blobStorage.SaveAsync(checksum, fetch.Content, cancellationToken);
            newSnapshot = SourceSnapshot.Create(
                snapshotId,
                tenantId,
                fetch.SourceName,
                fetch.SourceUrl,
                fetch.RetrievedAt,
                checksum,
                fetch.ContentType,
                fetch.Content.LongLength,
                storagePath,
                fetch.LicenseNote,
                fetch.IsSimulated);
        }

        var existingInstrument = await _instruments.GetBySourceAsync(
            fetch.SourceName,
            fetch.Instrument.SourceSeriesId,
            cancellationToken);

        var instrument = existingInstrument;
        Instrument? newInstrument = null;
        if (instrument is null)
        {
            instrument = Instrument.Create(
                DeterministicId.Create($"instrument|{tenantId}|{fetch.SourceName}|{fetch.Instrument.SourceSeriesId}"),
                tenantId,
                fetch.SourceName,
                fetch.Instrument.SourceSeriesId,
                fetch.Instrument.Commodity,
                fetch.Instrument.Unit,
                fetch.Instrument.Currency,
                fetch.Instrument.Frequency,
                fetch.Instrument.Timezone,
                fetch.IsSimulated,
                fetch.DataLabel,
                availableAt);
            newInstrument = instrument;
        }

        var vintageId = DeterministicId.Create(
            $"vintage|{tenantId}|{fetch.SourceName}|{fetch.Instrument.SourceSeriesId}|{checksum}");

        var normalizer = _normalizers.Get(fetch.SourceName);
        var normalization = normalizer.Normalize(fetch, instrument, snapshotId, vintageId, availableAt);
        if (normalization.Observations.Count == 0)
        {
            throw new ValidationException("Source snapshot contains no valid observations.");
        }

        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);

        if (newSnapshot is not null)
        {
            await _snapshots.AddAsync(newSnapshot, cancellationToken);
        }

        if (newInstrument is not null)
        {
            await _instruments.AddAsync(newInstrument, cancellationToken);
        }

        var writeResult = await _observations.UpsertBatchAsync(normalization.Observations, cancellationToken);

        if (normalization.QuarantinedRows.Count > 0)
        {
            var now = _timeProvider.GetUtcNow();
            var rows = normalization.QuarantinedRows
                .Select(q => QuarantineRow.Create(tenantId, run.Id, q.RowNumber, q.RawRow, q.Reason, now))
                .ToList();
            await _runs.AddQuarantineRowsAsync(rows, cancellationToken);
        }

        run.RecordIngestion(
            snapshotId,
            instrument.Id,
            writeResult.Inserted,
            writeResult.Updated,
            writeResult.Unchanged,
            normalization.QuarantinedRows.Count);
        await _runs.UpdateAsync(run, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return instrument;
    }

    private async Task AnalyzeAsync(
        IngestionRun run,
        Instrument instrument,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var cutoff = _timeProvider.GetUtcNow();
        var asOfObservations = await _observations.GetAsOfAsync(instrument.Id, null, null, cutoff, cancellationToken);
        if (asOfObservations.Count == 0)
        {
            throw new AnalyticsServiceException("No observations are available for analysis.");
        }

        var request = new RollingAnalyticsRequest(
            instrument.Id.ToString("D"),
            AnalyticsMethod.RobustZScoreMadReturns,
            new RollingAnalyticsParameters(
                _analyticsDefaults.RollingWindow,
                _analyticsDefaults.BaselineWindow,
                _analyticsDefaults.Threshold,
                _analyticsDefaults.MinBaselineObservations),
            "daily",
            asOfObservations.Select(o => new AnalyticsObservationInput(o.ObservedAt, o.Value)).ToList());

        var result = await _analyticsClient.ComputeRollingAsync(request, cancellationToken);
        ValidateAnalyticsResponse(result, request);

        var analysisRunId = Guid.NewGuid();
        var analysisRun = AnalysisRun.Create(
            analysisRunId,
            tenantId,
            instrument.Id,
            request.Method,
            result.ModelVersion,
            JsonSerializer.Serialize(request.Parameters, AnalyticsJson.Options),
            _timeProvider.GetUtcNow(),
            cutoff,
            result.ObservationCount,
            result.Anomalies.Count,
            JsonSerializer.Serialize(result, AnalyticsJson.Options),
            instrument.DataLabel);

        var anomalies = result.Anomalies
            .Select(a => Anomaly.Create(
                Guid.NewGuid(),
                tenantId,
                analysisRunId,
                instrument.Id,
                a.ObservedAt,
                request.Method,
                a.Score,
                a.Threshold,
                result.ModelVersion,
                a.Explanation))
            .ToList();

        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        await _analysisRuns.AddAsync(analysisRun, anomalies, cancellationToken);
        var finishedAt = _timeProvider.GetUtcNow();
        run.SetAnalysisResult(finishedAt, "succeeded", analysisRun.Id, null);
        run.MarkSucceeded(finishedAt);
        await _runs.UpdateAsync(run, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static void ValidateAnalyticsResponse(RollingAnalyticsResponse result, RollingAnalyticsRequest request)
    {
        if (!string.Equals(result.Method, request.Method, StringComparison.Ordinal))
        {
            throw new AnalyticsServiceException("Analytics service returned a different method.");
        }

        if (string.IsNullOrWhiteSpace(result.ModelVersion))
        {
            throw new AnalyticsServiceException("Analytics service returned no model version.");
        }

        if (result.ObservationCount != request.Observations.Count ||
            result.Points.Count != result.ObservationCount ||
            result.Anomalies.Count > result.ObservationCount)
        {
            throw new AnalyticsServiceException("Analytics service returned inconsistent counts.");
        }

        var firstDate = request.Observations[0].ObservedAt;
        var lastDate = request.Observations[^1].ObservedAt;
        if (result.Anomalies.Any(a => a.ObservedAt < firstDate || a.ObservedAt > lastDate))
        {
            throw new AnalyticsServiceException("Analytics service returned an anomaly outside the input range.");
        }
    }
}
