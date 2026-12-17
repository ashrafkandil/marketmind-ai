using MarketMind.Api.Configuration;
using MarketMind.Persistence.PostgreSql;

namespace MarketMind.Api.Composition;

/// <summary>
/// Composition-root selector for the persistence provider. The provider is
/// fixed at startup by Persistence:Provider; unsupported values fail closed.
/// </summary>
public static class PersistenceProviderRegistration
{
    public const string PostgreSqlProvider = "PostgreSql";

    public static IServiceCollection AddConfiguredPersistence(
        this IServiceCollection services,
        PersistenceOptions options)
    {
        if (string.Equals(options.Provider, PostgreSqlProvider, StringComparison.OrdinalIgnoreCase))
        {
            return services.AddPostgreSqlPersistence(options.ConnectionString ?? string.Empty);
        }

        throw new InvalidOperationException(
            $"Unsupported persistence provider '{options.Provider}'. Supported providers: {PostgreSqlProvider}. " +
            "SQL Server, MySQL/MariaDB and Oracle adapters are planned. See docs/persistence-providers.md.");
    }
}
