using MarketMind.Application.Contracts.Persistence;
using MarketMind.Persistence.PostgreSql.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MarketMind.Persistence.PostgreSql;

/// <summary>
/// Provider registration extension for the PostgreSQL adapter. Provider
/// packages, EF model, migrations and SQL live only in this adapter (and its
/// separate migrations assembly).
/// </summary>
public static class PostgreSqlPersistenceExtensions
{
    public const string MigrationsAssemblyName = "MarketMind.Persistence.PostgreSql.Migrations";

    public static IServiceCollection AddPostgreSqlPersistence(this IServiceCollection services, string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "PostgreSQL connection string is not configured. Set MARKETMIND_DB_CONNECTION or Persistence:ConnectionString.");
        }

        services.AddDbContext<MarketMindDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
            {
                npgsql.MigrationsAssembly(MigrationsAssemblyName);
                npgsql.MigrationsHistoryTable("__ef_migrations_history");
            }));

        services.TryAddScoped<ITenantContext>(_ => new FixedTenantContext("public"));

        services.AddScoped<IInstrumentRepository, PostgreSqlInstrumentRepository>();
        services.AddScoped<IObservationStore, PostgreSqlObservationStore>();
        services.AddScoped<ISourceSnapshotStore, PostgreSqlSourceSnapshotStore>();
        services.AddScoped<IIngestionRunRepository, PostgreSqlIngestionRunRepository>();
        services.AddScoped<IAnalysisRunRepository, PostgreSqlAnalysisRunRepository>();
        services.AddScoped<ITimeSeriesAnalytics, PostgreSqlTimeSeriesAnalytics>();
        services.AddScoped<IResearchDocumentRepository, UnsupportedResearchDocumentRepository>();
        services.AddScoped<IForecastRunRepository, UnsupportedForecastRunRepository>();
        services.AddScoped<IVectorIndex, UnavailableVectorIndex>();
        services.AddScoped<IUnitOfWork, PostgreSqlUnitOfWork>();
        services.AddScoped<IDatabaseCapabilities, PostgreSqlCapabilities>();
        services.AddScoped<IDatabaseInitializer, PostgreSqlDatabaseInitializer>();

        return services;
    }
}
