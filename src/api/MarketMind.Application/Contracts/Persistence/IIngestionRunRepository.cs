using MarketMind.Domain.Ingestion;

namespace MarketMind.Application.Contracts.Persistence;

public interface IIngestionRunRepository
{
    Task<IngestionRun?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<IngestionRun>> ListRecentAsync(int take, CancellationToken cancellationToken);

    Task AddAsync(IngestionRun run, CancellationToken cancellationToken);

    Task UpdateAsync(IngestionRun run, CancellationToken cancellationToken);

    Task AddQuarantineRowsAsync(IReadOnlyList<QuarantineRow> rows, CancellationToken cancellationToken);

    Task<IReadOnlyList<QuarantineRow>> GetQuarantineRowsAsync(Guid ingestionRunId, CancellationToken cancellationToken);
}
