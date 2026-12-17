namespace MarketMind.Application.Contracts.Persistence;

public sealed record DatabaseCapabilities(
    string ProviderName,
    int CapabilityVersion,
    string SchemaVersion,
    bool Transactions,
    bool AsOfVintageQueries,
    bool DecimalExactness,
    bool UtcInstants,
    bool ConcurrencyTokens,
    bool BulkUpsert,
    bool TimeSeriesAggregation,
    bool ResearchDocumentStorage,
    bool ForecastRunStorage,
    bool VectorSearch)
{
    /// <summary>Unknown capability names are reported as missing (fail closed).</summary>
    public bool Has(string capability) => capability switch
    {
        "Transactions" => Transactions,
        "AsOfVintageQueries" => AsOfVintageQueries,
        "DecimalExactness" => DecimalExactness,
        "UtcInstants" => UtcInstants,
        "ConcurrencyTokens" => ConcurrencyTokens,
        "BulkUpsert" => BulkUpsert,
        "TimeSeriesAggregation" => TimeSeriesAggregation,
        "ResearchDocumentStorage" => ResearchDocumentStorage,
        "ForecastRunStorage" => ForecastRunStorage,
        "VectorSearch" => VectorSearch,
        _ => false,
    };

    public IReadOnlyDictionary<string, bool> AsDictionary() => new Dictionary<string, bool>
    {
        ["Transactions"] = Transactions,
        ["AsOfVintageQueries"] = AsOfVintageQueries,
        ["DecimalExactness"] = DecimalExactness,
        ["UtcInstants"] = UtcInstants,
        ["ConcurrencyTokens"] = ConcurrencyTokens,
        ["BulkUpsert"] = BulkUpsert,
        ["TimeSeriesAggregation"] = TimeSeriesAggregation,
        ["ResearchDocumentStorage"] = ResearchDocumentStorage,
        ["ForecastRunStorage"] = ForecastRunStorage,
        ["VectorSearch"] = VectorSearch,
    };
}

public sealed record PersistenceRequirements(IReadOnlyList<string> RequiredCapabilities, bool RequireVectorSearch);

public sealed record ReadinessReport(
    bool IsReady,
    string ProviderName,
    int CapabilityVersion,
    string SchemaVersion,
    IReadOnlyList<string> MissingRequiredCapabilities,
    IReadOnlyList<string> Details);

/// <summary>Reports provider capabilities and validates readiness before serving traffic.</summary>
public interface IDatabaseCapabilities
{
    DatabaseCapabilities Current { get; }

    Task<ReadinessReport> ValidateReadinessAsync(PersistenceRequirements requirements, CancellationToken cancellationToken);
}

/// <summary>Applies provider migrations. Used only by the composition root when explicitly enabled.</summary>
public interface IDatabaseInitializer
{
    Task MigrateAsync(CancellationToken cancellationToken);
}
