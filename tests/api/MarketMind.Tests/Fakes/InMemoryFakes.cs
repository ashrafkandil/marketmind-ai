using MarketMind.Application.Common;
using MarketMind.Application.Contracts.Analytics;
using MarketMind.Application.Contracts.Ingestion;
using MarketMind.Application.Contracts.Persistence;
using MarketMind.Application.Contracts.Storage;
using MarketMind.Domain.Analytics;
using MarketMind.Domain.Ingestion;
using MarketMind.Domain.Instruments;
using MarketMind.Domain.Observations;

namespace MarketMind.Tests.Fakes;

internal sealed class FixedTimeProvider : TimeProvider
{
    public FixedTimeProvider(DateTimeOffset utcNow)
    {
        UtcNow = utcNow;
    }

    public DateTimeOffset UtcNow { get; set; }

    public override DateTimeOffset GetUtcNow() => UtcNow;
}

internal sealed class InMemoryRawSnapshotStorage : IRawSnapshotStorage
{
    public Dictionary<string, byte[]> Objects { get; } = new(StringComparer.Ordinal);

    public int SaveCalls { get; private set; }

    public Task<string> SaveAsync(string checksumSha256, byte[] content, CancellationToken cancellationToken)
    {
        SaveCalls++;
        Objects[checksumSha256] = content;
        return Task.FromResult($"sha256/{checksumSha256[..2]}/{checksumSha256}.bin");
    }
}

internal sealed class InMemoryInstrumentRepository : IInstrumentRepository
{
    private readonly Dictionary<Guid, Instrument> _items = new();

    public IReadOnlyCollection<Instrument> All => _items.Values;

    public Task<Instrument?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(_items.TryGetValue(id, out var instrument) ? instrument : null);

    public Task<Instrument?> GetBySourceAsync(string sourceName, string sourceSeriesId, CancellationToken cancellationToken) =>
        Task.FromResult(_items.Values.FirstOrDefault(i => i.SourceName == sourceName && i.SourceSeriesId == sourceSeriesId));

    public Task<IReadOnlyList<Instrument>> ListAsync(int skip, int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Instrument>>(
            _items.Values.OrderBy(i => i.SourceSeriesId, StringComparer.Ordinal).ThenBy(i => i.Id).Skip(skip).Take(take).ToList());

    public Task AddAsync(Instrument instrument, CancellationToken cancellationToken)
    {
        if (_items.Values.Any(i => i.SourceName == instrument.SourceName && i.SourceSeriesId == instrument.SourceSeriesId))
        {
            throw new DuplicateEntityException("Duplicate instrument.");
        }

        _items.Add(instrument.Id, instrument);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(Instrument instrument, long expectedRowVersion, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not needed in unit tests.");
}

internal sealed class InMemorySourceSnapshotStore : ISourceSnapshotStore
{
    private readonly Dictionary<Guid, SourceSnapshot> _items = new();

    public IReadOnlyCollection<SourceSnapshot> Items => _items.Values;

    public Task<SourceSnapshot?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(_items.TryGetValue(id, out var snapshot) ? snapshot : null);

    public Task<SourceSnapshot?> GetByChecksumAsync(string sourceName, string checksumSha256, CancellationToken cancellationToken) =>
        Task.FromResult(_items.Values.FirstOrDefault(s => s.SourceName == sourceName && s.ChecksumSha256 == checksumSha256));

    public Task AddAsync(SourceSnapshot snapshot, CancellationToken cancellationToken)
    {
        if (_items.Values.Any(s => s.ChecksumSha256 == snapshot.ChecksumSha256))
        {
            throw new DuplicateEntityException("Duplicate snapshot.");
        }

        _items.Add(snapshot.Id, snapshot);
        return Task.CompletedTask;
    }
}

internal sealed class InMemoryObservationStore : IObservationStore
{
    private readonly Dictionary<(Guid InstrumentId, DateTimeOffset ObservedAt, Guid VintageId), Observation> _items = new();

    public IReadOnlyCollection<Observation> All => _items.Values;

    public Task<ObservationWriteResult> UpsertBatchAsync(IReadOnlyList<Observation> observations, CancellationToken cancellationToken)
    {
        var inserted = 0;
        var updated = 0;
        var unchanged = 0;
        foreach (var observation in observations)
        {
            var key = (observation.InstrumentId, observation.ObservedAt, observation.VintageId);
            if (!_items.TryGetValue(key, out var existing))
            {
                _items[key] = observation;
                inserted++;
            }
            else if (existing.Value != observation.Value ||
                     existing.AvailableAt != observation.AvailableAt ||
                     existing.SourceSnapshotId != observation.SourceSnapshotId)
            {
                _items[key] = observation;
                updated++;
            }
            else
            {
                unchanged++;
            }
        }

        return Task.FromResult(new ObservationWriteResult(inserted, updated, unchanged));
    }

    public Task<IReadOnlyList<Observation>> GetAsOfAsync(
        Guid instrumentId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        DateTimeOffset asOf,
        CancellationToken cancellationToken)
    {
        var asOfUtc = asOf.ToUniversalTime();
        var rows = _items.Values
            .Where(o => o.InstrumentId == instrumentId && o.AvailableAt <= asOfUtc)
            .Where(o => from is null || o.ObservedAt >= from.Value.ToUniversalTime())
            .Where(o => to is null || o.ObservedAt <= to.Value.ToUniversalTime())
            .GroupBy(o => o.ObservedAt)
            .OrderBy(g => g.Key)
            .Select(g => g.OrderByDescending(o => o.AvailableAt).First())
            .ToList();
        return Task.FromResult<IReadOnlyList<Observation>>(rows);
    }
}

internal sealed class InMemoryIngestionRunRepository : IIngestionRunRepository
{
    private readonly Dictionary<Guid, IngestionRun> _runs = new();
    private readonly List<QuarantineRow> _quarantineRows = new();

    public Task<IngestionRun?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(_runs.TryGetValue(id, out var run) ? run : null);

    public Task<IReadOnlyList<IngestionRun>> ListRecentAsync(int take, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<IngestionRun>>(
            _runs.Values.OrderByDescending(r => r.RequestedAt).Take(take).ToList());

    public Task AddAsync(IngestionRun run, CancellationToken cancellationToken)
    {
        _runs.Add(run.Id, run);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(IngestionRun run, CancellationToken cancellationToken)
    {
        _runs[run.Id] = run;
        return Task.CompletedTask;
    }

    public Task AddQuarantineRowsAsync(IReadOnlyList<QuarantineRow> rows, CancellationToken cancellationToken)
    {
        _quarantineRows.AddRange(rows);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<QuarantineRow>> GetQuarantineRowsAsync(Guid ingestionRunId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<QuarantineRow>>(
            _quarantineRows.Where(r => r.IngestionRunId == ingestionRunId).OrderBy(r => r.Id).ToList());
}

internal sealed class InMemoryAnalysisRunRepository : IAnalysisRunRepository
{
    public List<AnalysisRun> Runs { get; } = [];

    public List<Anomaly> Anomalies { get; } = [];

    public Task AddAsync(AnalysisRun run, IReadOnlyList<Anomaly> anomalies, CancellationToken cancellationToken)
    {
        if (Runs.Any(r => r.Id == run.Id))
        {
            throw new DuplicateEntityException("Duplicate analysis run.");
        }

        Runs.Add(run);
        Anomalies.AddRange(anomalies);
        return Task.CompletedTask;
    }

    public Task<AnalysisResultBundle?> GetLatestAsync(Guid instrumentId, string method, CancellationToken cancellationToken)
    {
        var run = Runs
            .Where(r => r.InstrumentId == instrumentId && r.Method == method)
            .OrderByDescending(r => r.ComputedAt)
            .ThenByDescending(r => r.Id)
            .FirstOrDefault();
        if (run is null)
        {
            return Task.FromResult<AnalysisResultBundle?>(null);
        }

        var anomalies = Anomalies.Where(a => a.AnalysisRunId == run.Id).OrderBy(a => a.ObservedAt).ToList();
        return Task.FromResult<AnalysisResultBundle?>(new AnalysisResultBundle(run, anomalies));
    }
}

internal sealed class NoOpUnitOfWork : IUnitOfWork
{
    public Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IUnitOfWorkTransaction>(new NoOpTransaction());

    private sealed class NoOpTransaction : IUnitOfWorkTransaction
    {
        public Task CommitAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task RollbackAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

internal sealed class FakeAnalyticsClient : ITimeSeriesAnalyticsClient
{
    public RollingAnalyticsRequest? LastRequest { get; private set; }

    public Func<RollingAnalyticsRequest, RollingAnalyticsResponse>? Responder { get; set; }

    public Exception? Failure { get; set; }

    public Task<RollingAnalyticsResponse> ComputeRollingAsync(RollingAnalyticsRequest request, CancellationToken cancellationToken)
    {
        LastRequest = request;
        if (Failure is not null)
        {
            throw Failure;
        }

        var responder = Responder ?? throw new InvalidOperationException("Responder is not configured.");
        return Task.FromResult(responder(request));
    }
}

internal sealed class FakeSourceAdapter : ISourceAdapter
{
    private readonly byte[] _content;
    private readonly string _unit;
    private readonly DateTimeOffset _retrievedAt;

    public FakeSourceAdapter(byte[] content, DateTimeOffset retrievedAt, string unit = "USD per barrel")
    {
        _content = content;
        _retrievedAt = retrievedAt;
        _unit = unit;
    }

    public string SourceName => "synthetic-wti";

    public IReadOnlyList<string> SupportedSeriesIds { get; } = ["SYN-WTI-DAILY"];

    public Task<SourceFetchResult> FetchAsync(SourceFetchRequest request, CancellationToken cancellationToken)
    {
        return Task.FromResult(new SourceFetchResult(
            SourceName,
            new InstrumentDescriptor("SYN-WTI-DAILY", "WTI Crude Oil (synthetic)", _unit, "USD", "daily", "UTC"),
            _content,
            "text/csv; charset=utf-8",
            "repo://samples/test.csv",
            "CC0-1.0 synthetic test",
            true,
            "SIMULATED DATA - unit test series",
            _retrievedAt));
    }
}
