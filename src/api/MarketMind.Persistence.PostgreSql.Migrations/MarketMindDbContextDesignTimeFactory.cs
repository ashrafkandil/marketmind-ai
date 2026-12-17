using MarketMind.Persistence.PostgreSql;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MarketMind.Persistence.PostgreSql.Migrations;

/// <summary>
/// Design-time factory used only by `dotnet ef` to generate migrations into
/// this separate assembly. It never runs as part of the application.
/// </summary>
public sealed class MarketMindDbContextDesignTimeFactory : IDesignTimeDbContextFactory<MarketMindDbContext>
{
    public MarketMindDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("MARKETMIND_DB_CONNECTION")
            ?? "Host=127.0.0.1;Port=55433;Database=marketmind;Username=marketmind;Password=postgres";

        var options = new DbContextOptionsBuilder<MarketMindDbContext>()
            .UseNpgsql(connectionString, npgsql =>
            {
                npgsql.MigrationsAssembly(typeof(MarketMindDbContextDesignTimeFactory).Assembly.GetName().Name);
                npgsql.MigrationsHistoryTable("__ef_migrations_history");
            })
            .Options;

        return new MarketMindDbContext(options);
    }
}
