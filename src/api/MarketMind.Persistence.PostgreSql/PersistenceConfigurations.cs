using MarketMind.Domain.Analytics;
using MarketMind.Domain.Ingestion;
using MarketMind.Domain.Instruments;
using MarketMind.Domain.Observations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MarketMind.Persistence.PostgreSql.Configurations;

internal sealed class InstrumentConfiguration : IEntityTypeConfiguration<Instrument>
{
    public void Configure(EntityTypeBuilder<Instrument> builder)
    {
        builder.ToTable("instruments");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").UseCollation("C").HasMaxLength(128).IsRequired();
        builder.Property(x => x.SourceName).HasColumnName("source_name").UseCollation("C").HasMaxLength(100).IsRequired();
        builder.Property(x => x.SourceSeriesId).HasColumnName("source_series_id").UseCollation("C").HasMaxLength(200).IsRequired();
        builder.Property(x => x.Commodity).HasColumnName("commodity").HasMaxLength(200).IsRequired();
        builder.Property(x => x.Unit).HasColumnName("unit").HasMaxLength(100).IsRequired();
        builder.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsFixedLength().IsRequired();
        builder.Property(x => x.Frequency).HasColumnName("frequency").UseCollation("C").HasMaxLength(32).IsRequired();
        builder.Property(x => x.Timezone).HasColumnName("timezone").UseCollation("C").HasMaxLength(64).IsRequired();
        builder.Property(x => x.IsSimulated).HasColumnName("is_simulated").IsRequired();
        builder.Property(x => x.DataLabel).HasColumnName("data_label").HasMaxLength(500).IsRequired();
        builder.Property(x => x.RowVersion).HasColumnName("row_version").HasDefaultValue(0L).IsConcurrencyToken().IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasIndex(x => new { x.TenantId, x.SourceName, x.SourceSeriesId })
            .IsUnique()
            .HasDatabaseName("ux_instruments_tenant_source_series");
        builder.HasIndex(x => new { x.TenantId, x.SourceSeriesId })
            .HasDatabaseName("ix_instruments_tenant_series");
    }
}

internal sealed class SourceSnapshotConfiguration : IEntityTypeConfiguration<SourceSnapshot>
{
    public void Configure(EntityTypeBuilder<SourceSnapshot> builder)
    {
        builder.ToTable("source_snapshots");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").UseCollation("C").HasMaxLength(128).IsRequired();
        builder.Property(x => x.SourceName).HasColumnName("source_name").UseCollation("C").HasMaxLength(100).IsRequired();
        builder.Property(x => x.SourceUrl).HasColumnName("source_url").HasMaxLength(1000).IsRequired();
        builder.Property(x => x.RetrievedAt).HasColumnName("retrieved_at").IsRequired();
        builder.Property(x => x.ChecksumSha256).HasColumnName("checksum_sha256").UseCollation("C").HasMaxLength(64).IsFixedLength().IsRequired();
        builder.Property(x => x.ContentType).HasColumnName("content_type").HasMaxLength(128).IsRequired();
        builder.Property(x => x.ByteSize).HasColumnName("byte_size").IsRequired();
        builder.Property(x => x.StoragePath).HasColumnName("storage_path").HasMaxLength(500).IsRequired();
        builder.Property(x => x.LicenseNote).HasColumnName("license_note");
        builder.Property(x => x.IsSimulated).HasColumnName("is_simulated").IsRequired();

        builder.HasIndex(x => new { x.TenantId, x.SourceName, x.ChecksumSha256 })
            .IsUnique()
            .HasDatabaseName("ux_source_snapshots_tenant_source_checksum");
    }
}

internal sealed class ObservationConfiguration : IEntityTypeConfiguration<Observation>
{
    public void Configure(EntityTypeBuilder<Observation> builder)
    {
        builder.ToTable("observations");
        builder.HasKey(x => new { x.TenantId, x.InstrumentId, x.ObservedAt, x.VintageId });
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").UseCollation("C").HasMaxLength(128).IsRequired();
        builder.Property(x => x.InstrumentId).HasColumnName("instrument_id").IsRequired();
        builder.Property(x => x.ObservedAt).HasColumnName("observed_at").IsRequired();
        builder.Property(x => x.VintageId).HasColumnName("vintage_id").IsRequired();
        builder.Property(x => x.Value).HasColumnName("value").HasPrecision(18, 6).IsRequired();
        builder.Property(x => x.AvailableAt).HasColumnName("available_at").IsRequired();
        builder.Property(x => x.SourceSnapshotId).HasColumnName("source_snapshot_id").IsRequired();

        builder.HasOne<Instrument>()
            .WithMany()
            .HasForeignKey(x => x.InstrumentId)
            .HasConstraintName("fk_observations_instrument")
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SourceSnapshot>()
            .WithMany()
            .HasForeignKey(x => x.SourceSnapshotId)
            .HasConstraintName("fk_observations_snapshot")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.InstrumentId, x.ObservedAt, x.AvailableAt })
            .HasDatabaseName("ix_observations_asof");
    }
}

internal sealed class IngestionRunConfiguration : IEntityTypeConfiguration<IngestionRun>
{
    public void Configure(EntityTypeBuilder<IngestionRun> builder)
    {
        builder.ToTable("ingestion_runs");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").UseCollation("C").HasMaxLength(128).IsRequired();
        builder.Property(x => x.SourceName).HasColumnName("source_name").UseCollation("C").HasMaxLength(100).IsRequired();
        builder.Property(x => x.RequestedSeriesIdsJson).HasColumnName("requested_series_ids").HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasConversion<string>().UseCollation("C").HasMaxLength(32).IsRequired();
        builder.Property(x => x.RequestedAt).HasColumnName("requested_at").IsRequired();
        builder.Property(x => x.StartedAt).HasColumnName("started_at");
        builder.Property(x => x.CompletedAt).HasColumnName("completed_at");
        builder.Property(x => x.SnapshotId).HasColumnName("snapshot_id");
        builder.Property(x => x.InstrumentId).HasColumnName("instrument_id");
        builder.Property(x => x.InsertedCount).HasColumnName("inserted_count").IsRequired();
        builder.Property(x => x.UpdatedCount).HasColumnName("updated_count").IsRequired();
        builder.Property(x => x.UnchangedCount).HasColumnName("unchanged_count").IsRequired();
        builder.Property(x => x.QuarantinedCount).HasColumnName("quarantined_count").IsRequired();
        builder.Property(x => x.AnalysisStatus).HasColumnName("analysis_status").UseCollation("C").HasMaxLength(32);
        builder.Property(x => x.AnalysisRunId).HasColumnName("analysis_run_id");
        builder.Property(x => x.ErrorMessage).HasColumnName("error_message");

        builder.HasOne<SourceSnapshot>()
            .WithMany()
            .HasForeignKey(x => x.SnapshotId)
            .HasConstraintName("fk_ingestion_runs_snapshot")
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Instrument>()
            .WithMany()
            .HasForeignKey(x => x.InstrumentId)
            .HasConstraintName("fk_ingestion_runs_instrument")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.RequestedAt })
            .HasDatabaseName("ix_ingestion_runs_recent");
    }
}

internal sealed class QuarantineRowConfiguration : IEntityTypeConfiguration<QuarantineRow>
{
    public void Configure(EntityTypeBuilder<QuarantineRow> builder)
    {
        builder.ToTable("quarantine_rows");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedOnAdd();
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").UseCollation("C").HasMaxLength(128).IsRequired();
        builder.Property(x => x.IngestionRunId).HasColumnName("ingestion_run_id").IsRequired();
        builder.Property(x => x.RowNumber).HasColumnName("row_number");
        builder.Property(x => x.RawRow).HasColumnName("raw_row").IsRequired();
        builder.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(500).IsRequired();
        builder.Property(x => x.QuarantinedAt).HasColumnName("quarantined_at").IsRequired();

        builder.HasOne<IngestionRun>()
            .WithMany()
            .HasForeignKey(x => x.IngestionRunId)
            .HasConstraintName("fk_quarantine_rows_run")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.IngestionRunId })
            .HasDatabaseName("ix_quarantine_rows_run");
    }
}

internal sealed class AnalysisRunConfiguration : IEntityTypeConfiguration<AnalysisRun>
{
    public void Configure(EntityTypeBuilder<AnalysisRun> builder)
    {
        builder.ToTable("analysis_runs");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").UseCollation("C").HasMaxLength(128).IsRequired();
        builder.Property(x => x.InstrumentId).HasColumnName("instrument_id").IsRequired();
        builder.Property(x => x.Method).HasColumnName("method").UseCollation("C").HasMaxLength(128).IsRequired();
        builder.Property(x => x.ModelVersion).HasColumnName("model_version").UseCollation("C").HasMaxLength(64).IsRequired();
        builder.Property(x => x.ParametersJson).HasColumnName("parameters").HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.ComputedAt).HasColumnName("computed_at").IsRequired();
        builder.Property(x => x.InputCutoff).HasColumnName("input_cutoff").IsRequired();
        builder.Property(x => x.ObservationCount).HasColumnName("observation_count").IsRequired();
        builder.Property(x => x.AnomalyCount).HasColumnName("anomaly_count").IsRequired();
        builder.Property(x => x.ResultJson).HasColumnName("result").HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.DataLabel).HasColumnName("data_label").HasMaxLength(500).IsRequired();

        builder.HasOne<Instrument>()
            .WithMany()
            .HasForeignKey(x => x.InstrumentId)
            .HasConstraintName("fk_analysis_runs_instrument")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.InstrumentId, x.Method, x.ComputedAt })
            .HasDatabaseName("ix_analysis_runs_latest");
    }
}

internal sealed class AnomalyConfiguration : IEntityTypeConfiguration<Anomaly>
{
    public void Configure(EntityTypeBuilder<Anomaly> builder)
    {
        builder.ToTable("anomalies");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.TenantId).HasColumnName("tenant_id").UseCollation("C").HasMaxLength(128).IsRequired();
        builder.Property(x => x.AnalysisRunId).HasColumnName("analysis_run_id").IsRequired();
        builder.Property(x => x.InstrumentId).HasColumnName("instrument_id").IsRequired();
        builder.Property(x => x.ObservedAt).HasColumnName("observed_at").IsRequired();
        builder.Property(x => x.Method).HasColumnName("method").UseCollation("C").HasMaxLength(128).IsRequired();
        builder.Property(x => x.Score).HasColumnName("score").HasColumnType("double precision").IsRequired();
        builder.Property(x => x.Threshold).HasColumnName("threshold").HasColumnType("double precision").IsRequired();
        builder.Property(x => x.ModelVersion).HasColumnName("model_version").UseCollation("C").HasMaxLength(64).IsRequired();
        builder.Property(x => x.Explanation).HasColumnName("explanation").IsRequired();

        builder.HasOne<AnalysisRun>()
            .WithMany()
            .HasForeignKey(x => x.AnalysisRunId)
            .HasConstraintName("fk_anomalies_analysis_run")
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Instrument>()
            .WithMany()
            .HasForeignKey(x => x.InstrumentId)
            .HasConstraintName("fk_anomalies_instrument")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.InstrumentId, x.Method, x.ObservedAt })
            .HasDatabaseName("ix_anomalies_instrument_method_date");
    }
}
