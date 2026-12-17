using System.Text;
using MarketMind.Application.Common;
using MarketMind.Application.Contracts.Persistence;
using MarketMind.Domain.Instruments;
using MarketMind.Domain.Observations;
using Xunit;

namespace MarketMind.Persistence.Contracts;

/// <summary>
/// A fact that runs only when a real provider database is configured through
/// MARKETMIND_TEST_DB_CONNECTION. The same suite runs against PostgreSQL now
/// and against SQL Server when the second adapter milestone is added.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class ContractFactAttribute : FactAttribute
{
    public const string ConnectionVariable = "MARKETMIND_TEST_DB_CONNECTION";

    public ContractFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
        {
            Skip = $"Set {ConnectionVariable} to run the shared persistence contract suite against a real database.";
        }
    }
}

public sealed class PersistenceSession : IAsyncDisposable
{
    private readonly Func<ValueTask>? _dispose;

    public PersistenceSession(IServiceProvider services, string tenantId, Func<ValueTask>? dispose = null)
    {
        Services = services;
        TenantId = tenantId;
        _dispose = dispose;
    }

    public IServiceProvider Services { get; }

    public string TenantId { get; }

    public T Get<T>() where T : notnull =>
        (T)(Services.GetService(typeof(T)) ?? throw new InvalidOperationException($"Service {typeof(T).Name} is not registered."));

    public ValueTask DisposeAsync() => _dispose is null ? ValueTask.CompletedTask : _dispose();
}

/// <summary>
/// Shared persistence contract suite. Every adapter must pass this suite
/// against a real engine container before it is listed as supported.
/// Covers rollback, cancellation, concurrency, pagination, nulls, decimal
/// precision, UTC instants, uniqueness, tenant isolation, as-of revisions,
/// idempotent ingestion and fail-closed capabilities.
/// </summary>
public abstract partial class PersistenceContractTests : IAsyncLifetime
{
    protected abstract Task<PersistenceSession> OpenSessionAsync(string tenantId);

    public virtual Task InitializeAsync() => Task.CompletedTask;

    public virtual Task DisposeAsync() => Task.CompletedTask;

    protected static string NewTenant() => "tenant-" + Guid.NewGuid().ToString("N");

    protected static DateTimeOffset UtcDate(int year, int month, int day) =>
        new(year, month, day, 0, 0, 0, TimeSpan.Zero);

    protected static DateTimeOffset Utc(int year, int month, int day, int hour = 0, int minute = 0) =>
        new(year, month, day, hour, minute, 0, TimeSpan.Zero);

    protected static Instrument NewInstrument(string tenantId, string seriesSuffix, string unit = "USD per barrel")
    {
        return Instrument.Create(
            Guid.NewGuid(),
            tenantId,
            "synthetic-wti",
            $"SERIES-{seriesSuffix}",
            "WTI Crude Oil (synthetic)",
            unit,
            "USD",
            "daily",
            "UTC",
            true,
            "SIMULATED DATA - contract test",
            Utc(2026, 1, 1));
    }

    protected static SourceSnapshot NewSnapshot(
        string tenantId,
        string contentSeed,
        DateTimeOffset? retrievedAt = null,
        string? licenseNote = "CC0-1.0 synthetic data")
    {
        var checksum = Sha256Hex.Compute(Encoding.UTF8.GetBytes(contentSeed));
        return SourceSnapshot.Create(
            Guid.NewGuid(),
            tenantId,
            "synthetic-wti",
            "repo://samples/contract-test.csv",
            retrievedAt ?? Utc(2026, 1, 1),
            checksum,
            "text/csv",
            contentSeed.Length,
            $"sha256/test/{checksum}.bin",
            licenseNote,
            true);
    }

    protected static Observation NewObservation(
        string tenantId,
        Guid instrumentId,
        Guid snapshotId,
        DateTimeOffset observedAt,
        Guid vintageId,
        decimal value,
        DateTimeOffset availableAt)
    {
        return Observation.Create(tenantId, instrumentId, observedAt, vintageId, value, availableAt, snapshotId);
    }

    protected static async Task<(Instrument Instrument, SourceSnapshot Snapshot)> SeedInstrumentAndSnapshotAsync(
        PersistenceSession session,
        string seriesSuffix,
        DateTimeOffset? retrievedAt = null,
        string? licenseNote = "CC0-1.0 synthetic data")
    {
        var instrument = NewInstrument(session.TenantId, seriesSuffix);
        var snapshot = NewSnapshot(session.TenantId, $"seed-{session.TenantId}-{seriesSuffix}", retrievedAt, licenseNote);
        await session.Get<IInstrumentRepository>().AddAsync(instrument, CancellationToken.None);
        await session.Get<ISourceSnapshotStore>().AddAsync(snapshot, CancellationToken.None);
        return (instrument, snapshot);
    }
}
