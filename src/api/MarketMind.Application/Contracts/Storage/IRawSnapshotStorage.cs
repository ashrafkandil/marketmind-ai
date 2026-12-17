namespace MarketMind.Application.Contracts.Storage;

/// <summary>Object storage for raw source snapshots. Content is keyed by checksum.</summary>
public interface IRawSnapshotStorage
{
    /// <summary>Stores raw bytes unchanged and returns the storage-relative path.</summary>
    Task<string> SaveAsync(string checksumSha256, byte[] content, CancellationToken cancellationToken);
}
