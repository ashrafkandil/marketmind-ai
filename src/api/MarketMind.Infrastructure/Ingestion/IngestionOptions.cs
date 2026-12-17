namespace MarketMind.Infrastructure.Ingestion;

/// <summary>Configuration for ingestion: allowlisted local sources, size cap and snapshot directory.</summary>
public sealed class IngestionOptions
{
    public const string SectionName = "Ingestion";

    public int MaxSnapshotBytes { get; set; } = 5_000_000;

    public string RawSnapshotDirectory { get; set; } = "data/raw-snapshots";

    public Dictionary<string, SourceOptions> Sources { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class SourceOptions
{
    /// <summary>Path to the checked-in sample. Relative paths resolve against the workspace root.</summary>
    public string FilePath { get; set; } = string.Empty;

    /// <summary>Logical provenance URL recorded with the snapshot. No network request is made.</summary>
    public string SourceUrl { get; set; } = string.Empty;

    public string LicenseNote { get; set; } = string.Empty;

    public string Commodity { get; set; } = string.Empty;

    public string Unit { get; set; } = string.Empty;

    public string Currency { get; set; } = "USD";

    public string Frequency { get; set; } = "daily";

    public string Timezone { get; set; } = "UTC";

    public bool IsSimulated { get; set; } = true;

    public string DataLabel { get; set; } = string.Empty;
}
