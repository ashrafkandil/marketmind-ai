using System.Security.Cryptography;
using System.Text;

namespace MarketMind.Api.Http;

/// <summary>
/// Validates the X-Admin-Key header against MARKETMIND_ADMIN_KEY. Comparing
/// fixed-size hashes avoids timing and length leaks. Unconfigured keys fail closed.
/// </summary>
public sealed class AdminKeyValidator
{
    private readonly byte[]? _expectedHash;

    public AdminKeyValidator(string? configuredKey)
    {
        _expectedHash = string.IsNullOrWhiteSpace(configuredKey)
            ? null
            : SHA256.HashData(Encoding.UTF8.GetBytes(configuredKey));
    }

    public bool IsConfigured => _expectedHash is not null;

    public bool IsValid(string? providedKey)
    {
        if (_expectedHash is null || string.IsNullOrEmpty(providedKey))
        {
            return false;
        }

        var providedHash = SHA256.HashData(Encoding.UTF8.GetBytes(providedKey));
        return CryptographicOperations.FixedTimeEquals(providedHash, _expectedHash);
    }
}
