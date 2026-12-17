using MarketMind.Domain.Analytics;
using MarketMind.Domain.Ingestion;
using MarketMind.Domain.Instruments;
using MarketMind.Domain.Observations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace MarketMind.Persistence.PostgreSql;

/// <summary>Normalizes every DateTimeOffset written to and read from timestamptz.</summary>
public sealed class UtcDateTimeOffsetConverter : ValueConverter<DateTimeOffset, DateTimeOffset>
{
    public UtcDateTimeOffsetConverter()
        : base(value => value.ToUniversalTime(), value => value.ToUniversalTime())
    {
    }
}

/// <summary>
/// EF Core model for the PostgreSQL adapter. This type stays inside the
/// persistence adapter and is never exposed to domain or application services.
/// </summary>
public sealed class MarketMindDbContext : DbContext
{
    public MarketMindDbContext(DbContextOptions<MarketMindDbContext> options)
        : base(options)
    {
    }

    public DbSet<Instrument> Instruments => Set<Instrument>();

    public DbSet<SourceSnapshot> SourceSnapshots => Set<SourceSnapshot>();

    public DbSet<Observation> Observations => Set<Observation>();

    public DbSet<IngestionRun> IngestionRuns => Set<IngestionRun>();

    public DbSet<QuarantineRow> QuarantineRows => Set<QuarantineRow>();

    public DbSet<AnalysisRun> AnalysisRuns => Set<AnalysisRun>();

    public DbSet<Anomaly> Anomalies => Set<Anomaly>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTimeOffset>()
            .HaveConversion<UtcDateTimeOffsetConverter>()
            .HaveColumnType("timestamptz");
        configurationBuilder.Properties<decimal>().HaveColumnType("numeric(18,6)");
        configurationBuilder.Properties<Guid>().HaveColumnType("uuid");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MarketMindDbContext).Assembly);
    }
}
