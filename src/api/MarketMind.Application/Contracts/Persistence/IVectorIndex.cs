namespace MarketMind.Application.Contracts.Persistence;

public sealed record VectorSearchHit(Guid ChunkId, Guid DocumentId, double Score);

/// <summary>
/// Optional independent vector/search index port. It is selected separately
/// from the relational provider and fails closed when no index is configured.
/// </summary>
public interface IVectorIndex
{
    Task UpsertAsync(Guid documentId, Guid chunkId, float[] embedding, CancellationToken cancellationToken);

    Task<IReadOnlyList<VectorSearchHit>> SearchAsync(
        float[] queryEmbedding,
        DateTimeOffset asOf,
        int limit,
        CancellationToken cancellationToken);
}
