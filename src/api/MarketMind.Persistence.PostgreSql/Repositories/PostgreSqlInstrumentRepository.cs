using MarketMind.Application.Common;
using MarketMind.Application.Contracts.Persistence;
using MarketMind.Domain.Instruments;
using Microsoft.EntityFrameworkCore;

namespace MarketMind.Persistence.PostgreSql.Repositories;

internal sealed class PostgreSqlInstrumentRepository : IInstrumentRepository
{
    private readonly MarketMindDbContext _db;
    private readonly ITenantContext _tenant;

    public PostgreSqlInstrumentRepository(MarketMindDbContext db, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    public async Task<Instrument?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var tenantId = _tenant.TenantId;
        return await _db.Instruments
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, cancellationToken);
    }

    public async Task<Instrument?> GetBySourceAsync(string sourceName, string sourceSeriesId, CancellationToken cancellationToken)
    {
        var tenantId = _tenant.TenantId;
        return await _db.Instruments
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.TenantId == tenantId && x.SourceName == sourceName && x.SourceSeriesId == sourceSeriesId,
                cancellationToken);
    }

    public async Task<IReadOnlyList<Instrument>> ListAsync(int skip, int take, CancellationToken cancellationToken)
    {
        if (skip < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(skip), "skip must not be negative.");
        }

        if (take <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(take), "take must be positive.");
        }

        var tenantId = _tenant.TenantId;
        return await _db.Instruments
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId)
            .OrderBy(x => x.SourceSeriesId)
            .ThenBy(x => x.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(Instrument instrument, CancellationToken cancellationToken)
    {
        if (!string.Equals(instrument.TenantId, _tenant.TenantId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Instrument tenant does not match the current tenant scope.");
        }

        _db.Instruments.Add(instrument);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex))
        {
            _db.Entry(instrument).State = EntityState.Detached;
            throw new DuplicateEntityException("An instrument with this source and series already exists for the tenant.", ex);
        }

        _db.Entry(instrument).State = EntityState.Detached;
    }

    public async Task UpdateAsync(Instrument instrument, long expectedRowVersion, CancellationToken cancellationToken)
    {
        if (!string.Equals(instrument.TenantId, _tenant.TenantId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Instrument tenant does not match the current tenant scope.");
        }

        _db.Instruments.Update(instrument);
        _db.Entry(instrument).Property(x => x.RowVersion).OriginalValue = expectedRowVersion;
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            _db.Entry(instrument).State = EntityState.Detached;
            throw new ConcurrencyConflictException("The instrument was changed by another operation. Reload and retry.", ex);
        }

        _db.Entry(instrument).State = EntityState.Detached;
    }
}
