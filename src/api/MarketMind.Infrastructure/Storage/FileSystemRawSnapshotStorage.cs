using System.Text.RegularExpressions;
using MarketMind.Application.Contracts.Storage;

namespace MarketMind.Infrastructure.Storage;

/// <summary>
/// Local filesystem object store for raw snapshots. Files are content-addressed
/// by SHA-256 and written unchanged. A real object store can replace this
/// implementation behind IRawSnapshotStorage.
/// </summary>
public sealed class FileSystemRawSnapshotStorage : IRawSnapshotStorage
{
    private static readonly Regex ChecksumPattern = new("^[0-9a-f]{64}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly string _rootDirectory;

    public FileSystemRawSnapshotStorage(string rootDirectory)
    {
        _rootDirectory = Path.GetFullPath(rootDirectory);
    }

    public async Task<string> SaveAsync(string checksumSha256, byte[] content, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(checksumSha256) || !ChecksumPattern.IsMatch(checksumSha256))
        {
            throw new ArgumentException("Checksum must be 64 lowercase hex characters.", nameof(checksumSha256));
        }

        var relativePath = $"sha256/{checksumSha256[..2]}/{checksumSha256}.bin";
        var fullPath = Path.Combine(_rootDirectory, "sha256", checksumSha256[..2], checksumSha256 + ".bin");
        if (File.Exists(fullPath))
        {
            return relativePath;
        }

        var directory = Path.GetDirectoryName(fullPath)!;
        Directory.CreateDirectory(directory);
        var temporaryPath = $"{fullPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllBytesAsync(temporaryPath, content, cancellationToken);
            try
            {
                File.Move(temporaryPath, fullPath, overwrite: false);
            }
            catch (IOException) when (File.Exists(fullPath))
            {
                // Another writer stored the same content-addressed object first.
                File.Delete(temporaryPath);
            }
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }

        return relativePath;
    }
}
