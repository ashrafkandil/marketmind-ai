using MarketMind.Domain.Common;

namespace MarketMind.Domain.Ingestion;

/// <summary>One invalid source row kept for inspection instead of being loaded.</summary>
public sealed class QuarantineRow
{
    private QuarantineRow()
    {
    }

    public long Id { get; private set; }
    public string TenantId { get; private set; } = string.Empty;
    public Guid IngestionRunId { get; private set; }
    public int? RowNumber { get; private set; }
    public string RawRow { get; private set; } = string.Empty;
    public string Reason { get; private set; } = string.Empty;
    public DateTimeOffset QuarantinedAt { get; private set; }

    public static QuarantineRow Create(
        string tenantId,
        Guid ingestionRunId,
        int? rowNumber,
        string rawRow,
        string reason,
        DateTimeOffset quarantinedAt)
    {
        if (string.IsNullOrWhiteSpace(tenantId) || string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("Tenant id and quarantine reason must not be empty.");
        }

        if (ingestionRunId == Guid.Empty)
        {
            throw new ArgumentException("Ingestion run id must not be empty.", nameof(ingestionRunId));
        }

        var safeRaw = rawRow ?? string.Empty;
        if (safeRaw.Length > 1000)
        {
            safeRaw = safeRaw[..1000];
        }

        var safeReason = reason.Length > 500 ? reason[..500] : reason;

        return new QuarantineRow
        {
            TenantId = tenantId.Trim(),
            IngestionRunId = ingestionRunId,
            RowNumber = rowNumber,
            RawRow = safeRaw,
            Reason = safeReason.Trim(),
            QuarantinedAt = UtcInstant.Normalize(quarantinedAt),
        };
    }
}
