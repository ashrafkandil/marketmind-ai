using MarketMind.Domain.Research;

namespace MarketMind.Application.Contracts.Persistence;

/// <summary>Scaffolded contract for dated research documents (not implemented in the first milestone).</summary>
public interface IResearchDocumentRepository
{
    Task<SourceDocument?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task AddAsync(SourceDocument document, CancellationToken cancellationToken);

    /// <summary>Documents with PublishedAt not later than asOf, for as-of research retrieval.</summary>
    Task<IReadOnlyList<SourceDocument>> ListPublishedBeforeAsync(DateTimeOffset asOf, CancellationToken cancellationToken);
}
