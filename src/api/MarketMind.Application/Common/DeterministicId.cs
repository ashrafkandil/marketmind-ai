using System.Security.Cryptography;
using System.Text;

namespace MarketMind.Application.Common;

/// <summary>
/// Deterministic name-based UUID (RFC 9562 version 5 layout) used for
/// idempotent identifiers such as snapshots, instruments and vintages.
/// </summary>
public static class DeterministicId
{
    public static Guid Create(string name)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(name));
        Span<byte> bytes = stackalloc byte[16];
        hash.AsSpan(0, 16).CopyTo(bytes);
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x50);
        bytes[7] = (byte)((bytes[7] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }
}
