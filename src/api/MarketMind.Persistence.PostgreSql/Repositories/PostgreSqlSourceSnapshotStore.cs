using MarketMind.Application.Common;
using MarketMind.Application.Contracts.Persistence;
using MarketMind.Domain.Observations;
using Microsoft.EntityFrameworkCore;

namespace MarketMind.Persistence.PostgreSql.Repositories;

internal sealed class PostgreSqlSourceSnapshotStore : ISourceSnapshotStore
{
    private readonly MarketMindDbContext _db;
    private readonly ITenantContext _tenant;

    public PostgreSqlSourceSnapshotStore(MarketMindDbContext db, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
    }

    public async Task<SourceSnapshot?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var tenantId = _tenant.TenantId;
        return await _db.SourceSnapshots
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id && x.TenantId == tenantId, cancellationToken);
    }

    public async Task<SourceSnapshot?> GetByChecksumAsync(
        string sourceName,
        string checksumSha256,
        CancellationToken cancellationToken)
    {
        var tenantId = _tenant.TenantId;
        return await _db.SourceSnapshots
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.TenantId == tenantId && x.SourceName == sourceName && x.ChecksumSha256 == checksumSha256,
                cancellationToken);
    }

    public async Task AddAsync(SourceSnapshot snapshot, CancellationToken cancellationToken)
    {
        if (!string.Equals(snapshot.TenantId, _tenant.TenantId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Snapshot tenant does not match the current tenant scope.");
        }

        _db.SourceSnapshots.Add(snapshot);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex))
        {
            _db.Entry(snapshot).State = EntityState.Detached;
            throw new DuplicateEntityException("A snapshot with this tenant, source and checksum already exists.", ex);
        }
    }
}
