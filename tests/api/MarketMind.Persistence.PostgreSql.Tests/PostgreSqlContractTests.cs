using MarketMind.Application.Contracts.Persistence;
using MarketMind.Persistence.Contracts;
using MarketMind.Persistence.PostgreSql;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MarketMind.Persistence.PostgreSql.Tests;

/// <summary>
/// Runs the shared persistence contract suite against a real PostgreSQL
/// database (MARKETMIND_TEST_DB_CONNECTION). The same abstract suite will be
/// reused by the SQL Server milestone without modification.
/// </summary>
public sealed class PostgreSqlContractTests : PersistenceContractTests
{
    private static readonly SemaphoreSlim MigrationLock = new(1, 1);
    private static bool _migrated;

    private static string? ConnectionString => Environment.GetEnvironmentVariable(ContractFactAttribute.ConnectionVariable);

    public override async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(ConnectionString))
        {
            return;
        }

        await MigrationLock.WaitAsync();
        try
        {
            if (_migrated)
            {
                return;
            }

            await using var provider = BuildProvider("public");
            using var scope = provider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MarketMindDbContext>();
            await db.Database.MigrateAsync();
            _migrated = true;
        }
        finally
        {
            MigrationLock.Release();
        }
    }

    protected override Task<PersistenceSession> OpenSessionAsync(string tenantId)
    {
        var provider = BuildProvider(tenantId);
        return Task.FromResult(new PersistenceSession(provider, tenantId, async () =>
        {
            try
            {
                await CleanupTenantAsync(tenantId);
            }
            finally
            {
                await provider.DisposeAsync();
            }
        }));
    }

    private static ServiceProvider BuildProvider(string tenantId)
    {
        var connectionString = ConnectionString
            ?? throw new InvalidOperationException("MARKETMIND_TEST_DB_CONNECTION is not set.");
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<ITenantContext>(_ => new FixedTenantContext(tenantId));
        services.AddPostgreSqlPersistence(connectionString);
        return services.BuildServiceProvider();
    }

    private static async Task CleanupTenantAsync(string tenantId)
    {
        var connectionString = ConnectionString;
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        const string sql = """
            DELETE FROM anomalies WHERE tenant_id = @tenant;
            DELETE FROM analysis_runs WHERE tenant_id = @tenant;
            DELETE FROM quarantine_rows WHERE tenant_id = @tenant;
            DELETE FROM ingestion_runs WHERE tenant_id = @tenant;
            DELETE FROM observations WHERE tenant_id = @tenant;
            DELETE FROM source_snapshots WHERE tenant_id = @tenant;
            DELETE FROM instruments WHERE tenant_id = @tenant;
            """;
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("tenant", tenantId);
        await command.ExecuteNonQueryAsync();
    }
}
