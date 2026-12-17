using System.Text.RegularExpressions;
using MarketMind.Domain.Common;

namespace MarketMind.Domain.Observations;

/// <summary>
/// Provenance record for one raw source response: URL, retrieval time, checksum,
/// storage location and license note. The raw bytes are stored unchanged in the
/// snapshot store.
/// </summary>
public sealed class SourceSnapshot
{
    private static readonly Regex ChecksumPattern = new("^[0-9a-f]{64}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private SourceSnapshot()
    {
    }

    public Guid Id { get; private set; }
    public string TenantId { get; private set; } = string.Empty;
    public string SourceName { get; private set; } = string.Empty;
    public string SourceUrl { get; private set; } = string.Empty;
    public DateTimeOffset RetrievedAt { get; private set; }
    public string ChecksumSha256 { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public long ByteSize { get; private set; }
    public string StoragePath { get; private set; } = string.Empty;
    public string? LicenseNote { get; private set; }
    public bool IsSimulated { get; private set; }

    public static SourceSnapshot Create(
        Guid id,
        string tenantId,
        string sourceName,
        string sourceUrl,
        DateTimeOffset retrievedAt,
        string checksumSha256,
        string contentType,
        long byteSize,
        string storagePath,
        string? licenseNote,
        bool isSimulated)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Snapshot id must not be empty.", nameof(id));
        }

        if (string.IsNullOrEmpty(checksumSha256) || !ChecksumPattern.IsMatch(checksumSha256))
        {
            throw new ArgumentException("Checksum must be 64 lowercase hex characters (SHA-256).", nameof(checksumSha256));
        }

        if (byteSize < 0)
        {
            throw new ArgumentException("Byte size must not be negative.", nameof(byteSize));
        }

        if (string.IsNullOrWhiteSpace(tenantId) || string.IsNullOrWhiteSpace(sourceName) ||
            string.IsNullOrWhiteSpace(sourceUrl) || string.IsNullOrWhiteSpace(contentType) ||
            string.IsNullOrWhiteSpace(storagePath))
        {
            throw new ArgumentException("Snapshot provenance fields must not be empty.");
        }

        var normalizedLicense = string.IsNullOrWhiteSpace(licenseNote) ? null : licenseNote.Trim();

        return new SourceSnapshot
        {
            Id = id,
            TenantId = tenantId.Trim(),
            SourceName = sourceName.Trim(),
            SourceUrl = sourceUrl.Trim(),
            RetrievedAt = UtcInstant.Normalize(retrievedAt),
            ChecksumSha256 = checksumSha256,
            ContentType = contentType.Trim(),
            ByteSize = byteSize,
            StoragePath = storagePath.Trim(),
            LicenseNote = normalizedLicense,
            IsSimulated = isSimulated,
        };
    }
}
