using MarketMind.Domain.Instruments;
using MarketMind.Domain.Observations;

namespace MarketMind.Application.Contracts.Ingestion;

/// <summary>An invalid source row kept for inspection.</summary>
public sealed record QuarantineDraft(int? RowNumber, string RawRow, string Reason);

public sealed record NormalizationResult(
    IReadOnlyList<Observation> Observations,
    IReadOnlyList<QuarantineDraft> QuarantinedRows);

/// <summary>Maps one source snapshot into canonical observations and quarantined rows.</summary>
public interface ISourceNormalizer
{
    string SourceName { get; }

    /// <exception cref="Common.ValidationException">Source metadata or payload structure is invalid.</exception>
    NormalizationResult Normalize(
        SourceFetchResult fetch,
        Instrument instrument,
        Guid sourceSnapshotId,
        Guid vintageId,
        DateTimeOffset availableAt);
}

public interface ISourceNormalizerRegistry
{
    ISourceNormalizer Get(string sourceName);
}
