using System.Text.Json;
using MarketMind.Domain.Common;

namespace MarketMind.Domain.Ingestion;

public enum IngestionRunStatus
{
    Queued,
    Running,
    Succeeded,
    Failed,
}

/// <summary>State of one ingestion job (fetch, normalize, persist, analyze).</summary>
public sealed class IngestionRun
{
    private const int MaxErrorLength = 2000;

    private IngestionRun()
    {
    }

    public Guid Id { get; private set; }
    public string TenantId { get; private set; } = string.Empty;
    public string SourceName { get; private set; } = string.Empty;
    public string RequestedSeriesIdsJson { get; private set; } = "[]";
    public IngestionRunStatus Status { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public Guid? SnapshotId { get; private set; }
    public Guid? InstrumentId { get; private set; }
    public int InsertedCount { get; private set; }
    public int UpdatedCount { get; private set; }
    public int UnchangedCount { get; private set; }
    public int QuarantinedCount { get; private set; }
    public string? AnalysisStatus { get; private set; }
    public Guid? AnalysisRunId { get; private set; }
    public string? ErrorMessage { get; private set; }

    public static IngestionRun CreateQueued(
        Guid id,
        string tenantId,
        string sourceName,
        IReadOnlyList<string> seriesIds,
        DateTimeOffset requestedAt)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Ingestion run id must not be empty.", nameof(id));
        }

        if (string.IsNullOrWhiteSpace(tenantId) || string.IsNullOrWhiteSpace(sourceName))
        {
            throw new ArgumentException("Tenant id and source name must not be empty.");
        }

        if (seriesIds.Count == 0)
        {
            throw new ArgumentException("At least one series id is required.", nameof(seriesIds));
        }

        return new IngestionRun
        {
            Id = id,
            TenantId = tenantId.Trim(),
            SourceName = sourceName.Trim(),
            RequestedSeriesIdsJson = JsonSerializer.Serialize(seriesIds),
            Status = IngestionRunStatus.Queued,
            RequestedAt = UtcInstant.Normalize(requestedAt),
        };
    }

    public IReadOnlyList<string> GetRequestedSeriesIds() =>
        JsonSerializer.Deserialize<List<string>>(RequestedSeriesIdsJson) ?? [];

    public void MarkRunning(DateTimeOffset startedAt)
    {
        if (Status != IngestionRunStatus.Queued)
        {
            throw new InvalidOperationException($"Cannot start ingestion run in status {Status}.");
        }

        Status = IngestionRunStatus.Running;
        StartedAt = UtcInstant.Normalize(startedAt);
    }

    /// <summary>
    /// Records the committed ingestion result while the run stays <see cref="IngestionRunStatus.Running"/>.
    /// The run becomes terminal only after the analysis step ends.
    /// </summary>
    public void RecordIngestion(
        Guid snapshotId,
        Guid instrumentId,
        int inserted,
        int updated,
        int unchanged,
        int quarantined)
    {
        if (Status != IngestionRunStatus.Running)
        {
            throw new InvalidOperationException($"Cannot record ingestion in status {Status}.");
        }

        SnapshotId = snapshotId;
        InstrumentId = instrumentId;
        InsertedCount = inserted;
        UpdatedCount = updated;
        UnchangedCount = unchanged;
        QuarantinedCount = quarantined;
    }

    public void MarkSucceeded(DateTimeOffset completedAt)
    {
        if (Status != IngestionRunStatus.Running)
        {
            throw new InvalidOperationException($"Cannot complete ingestion run in status {Status}.");
        }

        Status = IngestionRunStatus.Succeeded;
        CompletedAt = UtcInstant.Normalize(completedAt);
    }

    public void SetAnalysisResult(DateTimeOffset finishedAt, string analysisStatus, Guid? analysisRunId, string? errorMessage)
    {
        AnalysisStatus = analysisStatus;
        AnalysisRunId = analysisRunId;
        ErrorMessage = Truncate(errorMessage);
        CompletedAt = UtcInstant.Normalize(finishedAt);
    }

    public void MarkFailed(DateTimeOffset completedAt, string errorMessage)
    {
        Status = IngestionRunStatus.Failed;
        CompletedAt = UtcInstant.Normalize(completedAt);
        ErrorMessage = Truncate(errorMessage);
    }

    private static string? Truncate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Length <= MaxErrorLength ? value : value[..MaxErrorLength];
    }
}
