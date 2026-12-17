using MarketMind.Application.Common;
using MarketMind.Application.Contracts.Persistence;
using MarketMind.Domain.Ingestion;
using Microsoft.EntityFrameworkCore;

namespace MarketMind.Persistence.PostgreSql.Repositories;

internal sealed class PostgreSqlIngestionRunRepository : IIngestionRunRepository
{
    private readonly MarketMindDbContext _db;
    private readonly ITenantContext _tenant;

    public PostgreSqlIngestionRunRepository(MarketMindDbContext db, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    public async Task<IngestionRun?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var tenantId = _tenant.TenantId;
        return await _db.IngestionRuns
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, cancellationToken);
    }

    public async Task<IReadOnlyList<IngestionRun>> ListRecentAsync(int take, CancellationToken cancellationToken)
    {
        if (take <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(take), "take must be positive.");
        }

        var tenantId = _tenant.TenantId;
        return await _db.IngestionRuns
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId)
            .OrderByDescending(x => x.RequestedAt)
            .ThenByDescending(x => x.Id)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(IngestionRun run, CancellationToken cancellationToken)
    {
        if (!string.Equals(run.TenantId, _tenant.TenantId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Ingestion run tenant does not match the current tenant scope.");
        }

        _db.IngestionRuns.Add(run);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex))
        {
            _db.Entry(run).State = EntityState.Detached;
            throw new DuplicateEntityException("An ingestion run with this id already exists.", ex);
        }

        _db.Entry(run).State = EntityState.Detached;
    }

    public async Task UpdateAsync(IngestionRun run, CancellationToken cancellationToken)
    {
        if (!string.Equals(run.TenantId, _tenant.TenantId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Ingestion run tenant does not match the current tenant scope.");
        }

        _db.IngestionRuns.Update(run);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task AddQuarantineRowsAsync(IReadOnlyList<QuarantineRow> rows, CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            return;
        }

        var tenantId = _tenant.TenantId;
        if (rows.Any(row => !string.Equals(row.TenantId, tenantId, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("Quarantine row tenant does not match the current tenant scope.");
        }

        _db.QuarantineRows.AddRange(rows);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<QuarantineRow>> GetQuarantineRowsAsync(Guid ingestionRunId, CancellationToken cancellationToken)
    {
        var tenantId = _tenant.TenantId;
        return await _db.QuarantineRows
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.IngestionRunId == ingestionRunId)
            .OrderBy(x => x.Id)
            .ToListAsync(cancellationToken);
    }
}
