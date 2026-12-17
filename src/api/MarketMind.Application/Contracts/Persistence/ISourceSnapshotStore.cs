using MarketMind.Domain.Observations;

namespace MarketMind.Application.Contracts.Persistence;

public interface ISourceSnapshotStore
{
    Task<SourceSnapshot?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<SourceSnapshot?> GetByChecksumAsync(string sourceName, string checksumSha256, CancellationToken cancellationToken);

    Task AddAsync(SourceSnapshot snapshot, CancellationToken cancellationToken);
}
