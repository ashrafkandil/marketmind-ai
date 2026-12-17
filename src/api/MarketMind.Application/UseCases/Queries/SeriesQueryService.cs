using System.Text.Json;
using MarketMind.Application.Common;
using MarketMind.Application.Contracts.Analytics;
using MarketMind.Application.Contracts.Persistence;
using MarketMind.Application.Serialization;
using MarketMind.Domain.Analytics;
using MarketMind.Domain.Common;
using MarketMind.Domain.Instruments;

namespace MarketMind.Application.UseCases.Queries;

/// <summary>Read-side use cases for series, anomalies, analytics and ingestion status.</summary>
public sealed class SeriesQueryService
{
    private readonly IInstrumentRepository _instruments;
    private readonly IObservationStore _observations;
    private readonly IAnalysisRunRepository _analysisRuns;
    private readonly IIngestionRunRepository _ingestionRuns;
    private readonly TimeProvider _timeProvider;
    private readonly QueryOptions _options;

    public SeriesQueryService(
        IInstrumentRepository instruments,
        IObservationStore observations,
        IAnalysisRunRepository analysisRuns,
        IIngestionRunRepository ingestionRuns,
        TimeProvider timeProvider,
        QueryOptions options)
    {
        _instruments = instruments;
        _observations = observations;
        _analysisRuns = analysisRuns;
        _ingestionRuns = ingestionRuns;
        _timeProvider = timeProvider;
        _options = options;
    }

    public async Task<IReadOnlyList<InstrumentDto>> ListInstrumentsAsync(CancellationToken cancellationToken)
    {
        var instruments = await _instruments.ListAsync(0, 200, cancellationToken);
        return instruments.Select(MapInstrument).ToList();
    }

    public async Task<SeriesObservationsResponse> GetObservationsAsync(
        Guid instrumentId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        DateTimeOffset? asOf,
        string? frequency,
        CancellationToken cancellationToken)
    {
        var normalizedFrequency = string.IsNullOrWhiteSpace(frequency) ? "daily" : frequency.Trim().ToLowerInvariant();
        if (!string.Equals(normalizedFrequency, "daily", StringComparison.Ordinal))
        {
            throw new ValidationException("Only 'daily' frequency is supported in the first milestone.");
        }

        var instrument = await RequireInstrumentAsync(instrumentId, cancellationToken);
        var normalizedFrom = from?.ToUniversalTime();
        var normalizedTo = to?.ToUniversalTime();
        if (normalizedFrom is not null && normalizedTo is not null && normalizedFrom > normalizedTo)
        {
            throw new ValidationException("'from' must not be later than 'to'.");
        }

        var cutoff = asOf?.ToUniversalTime() ?? _timeProvider.GetUtcNow();
        var rows = await _observations.GetAsOfAsync(instrumentId, normalizedFrom, normalizedTo, cutoff, cancellationToken);

        var latestObservedAt = rows.Count > 0 ? rows.Max(o => o.ObservedAt) : (DateTimeOffset?)null;
        var latestAvailableAt = rows.Count > 0 ? rows.Max(o => o.AvailableAt) : (DateTimeOffset?)null;
        var ageHours = latestObservedAt is null
            ? (double?)null
            : Math.Max(0d, (_timeProvider.GetUtcNow() - latestObservedAt.Value).TotalHours);
        var isStale = ageHours is null || ageHours.Value > _options.StaleAfterHours;

        var freshness = new FreshnessDto(
            latestObservedAt,
            latestAvailableAt,
            ageHours is null ? null : Math.Round(ageHours.Value, 2),
            isStale,
            _options.StaleAfterHours,
            instrument.IsSimulated,
            instrument.DataLabel,
            rows.Count);

        return new SeriesObservationsResponse(
            MapInstrument(instrument),
            normalizedFrom,
            normalizedTo,
            cutoff,
            normalizedFrequency,
            new UnitsDto(instrument.Unit, instrument.Currency, instrument.Frequency, instrument.Timezone),
            freshness,
            rows.Select(o => new ObservationDto(o.ObservedAt, o.AvailableAt, o.VintageId, o.Value, o.SourceSnapshotId)).ToList());
    }

    public async Task<AnomaliesResponse> GetAnomaliesAsync(
        Guid instrumentId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        string? method,
        CancellationToken cancellationToken)
    {
        var normalizedMethod = string.IsNullOrWhiteSpace(method) ? AnalyticsMethod.RobustZScoreMadReturns : method.Trim();
        await RequireInstrumentAsync(instrumentId, cancellationToken);

        var normalizedFrom = from?.ToUniversalTime();
        var normalizedTo = to?.ToUniversalTime();
        if (normalizedFrom is not null && normalizedTo is not null && normalizedFrom > normalizedTo)
        {
            throw new ValidationException("'from' must not be later than 'to'.");
        }

        var bundle = await _analysisRuns.GetLatestAsync(instrumentId, normalizedMethod, cancellationToken);
        if (bundle is null)
        {
            return new AnomaliesResponse(instrumentId, normalizedMethod, null, null, null, null, null, []);
        }

        var filtered = bundle.Anomalies
            .Where(a => normalizedFrom is null || a.ObservedAt >= normalizedFrom)
            .Where(a => normalizedTo is null || a.ObservedAt <= normalizedTo)
            .OrderBy(a => a.ObservedAt)
            .Select(a => new AnomalyDto(
                a.ObservedAt,
                UtcInstant.ToIsoDate(a.ObservedAt),
                a.Method,
                a.Score,
                a.Threshold,
                a.ModelVersion,
                a.Explanation))
            .ToList();

        return new AnomaliesResponse(
            instrumentId,
            bundle.Run.Method,
            bundle.Run.ModelVersion,
            bundle.Run.Id,
            bundle.Run.ComputedAt,
            bundle.Run.InputCutoff,
            bundle.Run.DataLabel,
            filtered);
    }

    public async Task<SeriesAnalyticsResponse> GetAnalyticsAsync(
        Guid instrumentId,
        string? method,
        CancellationToken cancellationToken)
    {
        var normalizedMethod = string.IsNullOrWhiteSpace(method) ? AnalyticsMethod.RobustZScoreMadReturns : method.Trim();
        await RequireInstrumentAsync(instrumentId, cancellationToken);

        var bundle = await _analysisRuns.GetLatestAsync(instrumentId, normalizedMethod, cancellationToken);
        if (bundle is null)
        {
            throw new NotFoundException("No analysis run exists for this instrument and method.");
        }

        RollingAnalyticsResponse? stored;
        try
        {
            stored = JsonSerializer.Deserialize<RollingAnalyticsResponse>(bundle.Run.ResultJson, AnalyticsJson.Options);
        }
        catch (JsonException ex)
        {
            throw new AnalyticsServiceException("Stored analysis result could not be read.", ex);
        }

        if (stored is null)
        {
            throw new AnalyticsServiceException("Stored analysis result is empty.");
        }

        var anomalies = bundle.Anomalies
            .OrderBy(a => a.ObservedAt)
            .Select(a => new RollingAnomaly(
                a.ObservedAt,
                UtcInstant.ToIsoDate(a.ObservedAt),
                a.Score,
                a.Threshold,
                a.Explanation))
            .ToList();

        return new SeriesAnalyticsResponse(
            instrumentId,
            bundle.Run.Method,
            bundle.Run.ModelVersion,
            bundle.Run.Id,
            bundle.Run.ComputedAt,
            bundle.Run.InputCutoff,
            bundle.Run.ObservationCount,
            bundle.Run.AnomalyCount,
            bundle.Run.DataLabel,
            stored.MissingSessions,
            stored.Points,
            anomalies);
    }

    public async Task<IngestionRunDto> GetIngestionRunAsync(Guid id, CancellationToken cancellationToken)
    {
        var run = await _ingestionRuns.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException("Ingestion run was not found.");

        return new IngestionRunDto(
            run.Id,
            run.Status.ToString(),
            run.SourceName,
            run.GetRequestedSeriesIds(),
            run.RequestedAt,
            run.StartedAt,
            run.CompletedAt,
            run.SnapshotId,
            run.InstrumentId,
            run.InsertedCount,
            run.UpdatedCount,
            run.UnchangedCount,
            run.QuarantinedCount,
            run.AnalysisStatus,
            run.AnalysisRunId,
            run.ErrorMessage);
    }

    private async Task<Instrument> RequireInstrumentAsync(Guid instrumentId, CancellationToken cancellationToken)
    {
        return await _instruments.GetByIdAsync(instrumentId, cancellationToken)
            ?? throw new NotFoundException("Instrument was not found.");
    }

    private static InstrumentDto MapInstrument(Instrument instrument) => new(
        instrument.Id,
        instrument.SourceName,
        instrument.SourceSeriesId,
        instrument.Commodity,
        instrument.Unit,
        instrument.Currency,
        instrument.Frequency,
        instrument.Timezone,
        instrument.IsSimulated,
        instrument.DataLabel);
}
