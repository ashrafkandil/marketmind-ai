using MarketMind.Application.Common;
using MarketMind.Application.Contracts.Persistence;
using MarketMind.Domain.Forecasting;
using MarketMind.Domain.Research;

namespace MarketMind.Persistence.PostgreSql.Repositories;

/// <summary>
/// Contract scaffold for the research milestone. The PostgreSQL adapter reports
/// ResearchDocumentStorage=false and fails closed instead of pretending to work.
/// </summary>
internal sealed class UnsupportedResearchDocumentRepository : IResearchDocumentRepository
{
    private const string Message = "Research document storage is not implemented in the first milestone.";

    public Task<SourceDocument?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        throw new NotSupportedFeatureException(Message);

    public Task AddAsync(SourceDocument document, CancellationToken cancellationToken) =>
        throw new NotSupportedFeatureException(Message);

    public Task<IReadOnlyList<SourceDocument>> ListPublishedBeforeAsync(DateTimeOffset asOf, CancellationToken cancellationToken) =>
        throw new NotSupportedFeatureException(Message);
}

/// <summary>Contract scaffold for the forecast evaluation milestone.</summary>
internal sealed class UnsupportedForecastRunRepository : IForecastRunRepository
{
    private const string Message = "Forecast run storage is not implemented in the first milestone.";

    public Task<ForecastRun?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        throw new NotSupportedFeatureException(Message);

    public Task AddAsync(ForecastRun run, IReadOnlyList<ForecastPoint> points, CancellationToken cancellationToken) =>
        throw new NotSupportedFeatureException(Message);
}

/// <summary>
/// Vector/search index is selected separately from the relational provider.
/// No independent vector store is configured in the first milestone.
/// </summary>
internal sealed class UnavailableVectorIndex : IVectorIndex
{
    private const string Message = "No vector/search index is configured. Vector search is not available in the first milestone.";

    public Task UpsertAsync(Guid documentId, Guid chunkId, float[] embedding, CancellationToken cancellationToken) =>
        throw new NotSupportedFeatureException(Message);

    public Task<IReadOnlyList<VectorSearchHit>> SearchAsync(
        float[] queryEmbedding,
        DateTimeOffset asOf,
        int limit,
        CancellationToken cancellationToken) =>
        throw new NotSupportedFeatureException(Message);
}
