using System.Security.Cryptography;

namespace MarketMind.Application.Common;

public static class Sha256Hex
{
    /// <summary>Returns the lowercase hexadecimal SHA-256 digest of the bytes.</summary>
    public static string Compute(byte[] content) =>
        Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
}
