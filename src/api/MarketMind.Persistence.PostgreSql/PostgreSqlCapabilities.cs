using MarketMind.Application.Contracts.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MarketMind.Persistence.PostgreSql;

/// <summary>
/// Capability and readiness reporting for the PostgreSQL adapter. Readiness
/// fails closed when migrations are pending, the schema is missing, or a
/// configured required capability is unavailable (for example vector search).
/// </summary>
public sealed class PostgreSqlCapabilities : IDatabaseCapabilities
{
    public const string ProviderName = "PostgreSql";
    public const int CurrentCapabilityVersion = 1;
    public const string CurrentSchemaVersion = "0001_initial";

    public static readonly DatabaseCapabilities Capabilities = new(
        ProviderName,
        CurrentCapabilityVersion,
        CurrentSchemaVersion,
        Transactions: true,
        AsOfVintageQueries: true,
        DecimalExactness: true,
        UtcInstants: true,
        ConcurrencyTokens: true,
        BulkUpsert: true,
        TimeSeriesAggregation: true,
        ResearchDocumentStorage: false,
        ForecastRunStorage: false,
        VectorSearch: false);

    private readonly MarketMindDbContext _db;

    public PostgreSqlCapabilities(MarketMindDbContext db)
    {
        _db = db;
    }

    public DatabaseCapabilities Current => Capabilities;

    public async Task<ReadinessReport> ValidateReadinessAsync(
        PersistenceRequirements requirements,
        CancellationToken cancellationToken)
    {
        var missing = requirements.RequiredCapabilities
            .Where(capability => !Current.Has(capability))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (requirements.RequireVectorSearch && !Current.VectorSearch)
        {
            missing.Add("VectorSearch");
        }

        missing = missing.Distinct(StringComparer.Ordinal).ToList();

        var details = new List<string>();
        var databaseReady = true;
        try
        {
            var pending = (await _db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
            var applied = (await _db.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();

            if (pending.Count > 0)
            {
                databaseReady = false;
                details.Add($"Pending migrations: {string.Join(", ", pending)}.");
            }

            if (applied.Count == 0)
            {
                databaseReady = false;
                details.Add("No database migrations are applied.");
            }
            else if (!applied.Any(name => name.EndsWith("_InitialCreate", StringComparison.Ordinal)))
            {
                databaseReady = false;
                details.Add("Expected migration InitialCreate is not applied.");
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Never include connection strings or provider messages in readiness output.
            databaseReady = false;
            details.Add($"Database readiness check failed ({ex.GetType().Name}).");
        }

        return new ReadinessReport(
            databaseReady && missing.Count == 0,
            Current.ProviderName,
            Current.CapabilityVersion,
            Current.SchemaVersion,
            missing,
            details);
    }
}

public sealed class PostgreSqlDatabaseInitializer : IDatabaseInitializer
{
    private readonly MarketMindDbContext _db;

    public PostgreSqlDatabaseInitializer(MarketMindDbContext db)
    {
        _db = db;
    }

    public Task MigrateAsync(CancellationToken cancellationToken) => _db.Database.MigrateAsync(cancellationToken);
}
