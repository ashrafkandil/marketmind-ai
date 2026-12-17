namespace MarketMind.Domain.Research;

/// <summary>Scaffolded contract type for the research milestone (not persisted yet).</summary>
public sealed record SourceDocument(
    Guid Id,
    string TenantId,
    string Url,
    DateTimeOffset PublishedAt,
    DateTimeOffset FetchedAt,
    string ChecksumSha256,
    string? LicenseNote);

/// <summary>Scaffolded contract type for a chunk of a research document.</summary>
public sealed record ResearchChunk(
    Guid Id,
    Guid DocumentId,
    int Sequence,
    string Content);
