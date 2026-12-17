using MarketMind.Application.Common;
using MarketMind.Application.Contracts.Persistence;
using MarketMind.Domain.Analytics;
using Microsoft.EntityFrameworkCore;

namespace MarketMind.Persistence.PostgreSql.Repositories;

internal sealed class PostgreSqlAnalysisRunRepository : IAnalysisRunRepository
{
    private readonly MarketMindDbContext _db;
    private readonly ITenantContext _tenant;

    public PostgreSqlAnalysisRunRepository(MarketMindDbContext db, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    public async Task AddAsync(AnalysisRun run, IReadOnlyList<Anomaly> anomalies, CancellationToken cancellationToken)
    {
        var tenantId = _tenant.TenantId;
        if (!string.Equals(run.TenantId, tenantId, StringComparison.Ordinal) ||
            anomalies.Any(a => !string.Equals(a.TenantId, tenantId, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("Analysis run tenant does not match the current tenant scope.");
        }

        if (anomalies.Any(a => a.AnalysisRunId != run.Id || a.InstrumentId != run.InstrumentId))
        {
            throw new InvalidOperationException("Anomalies must belong to the analysis run and instrument.");
        }

        var ownsInstrument = await _db.Instruments
            .AnyAsync(x => x.Id == run.InstrumentId && x.TenantId == tenantId, cancellationToken);
        if (!ownsInstrument)
        {
            throw new ValidationException("Analysis run references an instrument outside the current tenant scope.");
        }

        _db.AnalysisRuns.Add(run);
        if (anomalies.Count > 0)
        {
            _db.Anomalies.AddRange(anomalies);
        }

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex))
        {
            _db.ChangeTracker.Clear();
            throw new DuplicateEntityException("The analysis run or one of its anomalies already exists.", ex);
        }

        _db.ChangeTracker.Clear();
    }

    public async Task<AnalysisResultBundle?> GetLatestAsync(
        Guid instrumentId,
        string method,
        CancellationToken cancellationToken)
    {
        var tenantId = _tenant.TenantId;
        var run = await _db.AnalysisRuns
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.InstrumentId == instrumentId && x.Method == method)
            .OrderByDescending(x => x.ComputedAt)
            .ThenByDescending(x => x.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (run is null)
        {
            return null;
        }

        var anomalies = await _db.Anomalies
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.AnalysisRunId == run.Id)
            .OrderBy(x => x.ObservedAt)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);

        return new AnalysisResultBundle(run, anomalies);
    }
}
