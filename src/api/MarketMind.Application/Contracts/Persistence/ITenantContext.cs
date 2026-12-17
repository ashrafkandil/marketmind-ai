namespace MarketMind.Application.Contracts.Persistence;

/// <summary>Owner scope applied by every repository call. Defaults to the public tenant.</summary>
public interface ITenantContext
{
    string TenantId { get; }
}

public sealed class FixedTenantContext : ITenantContext
{
    public FixedTenantContext(string tenantId)
    {
        if (string.IsNullOrWhiteSpace(tenantId))
        {
            throw new ArgumentException("Tenant id must not be empty.", nameof(tenantId));
        }

        TenantId = tenantId.Trim();
    }

    public string TenantId { get; }
}
