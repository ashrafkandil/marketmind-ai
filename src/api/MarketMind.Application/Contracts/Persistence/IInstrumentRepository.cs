using MarketMind.Domain.Instruments;

namespace MarketMind.Application.Contracts.Persistence;

/// <summary>Use-case-specific repository for instrument metadata.</summary>
public interface IInstrumentRepository
{
    Task<Instrument?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<Instrument?> GetBySourceAsync(string sourceName, string sourceSeriesId, CancellationToken cancellationToken);

    /// <summary>Stable pagination ordered by SourceSeriesId, then Id.</summary>
    Task<IReadOnlyList<Instrument>> ListAsync(int skip, int take, CancellationToken cancellationToken);

    /// <exception cref="Common.DuplicateEntityException">Tenant + source + series already exists.</exception>
    Task AddAsync(Instrument instrument, CancellationToken cancellationToken);

    /// <exception cref="Common.ConcurrencyConflictException">The stored RowVersion differs from expectedRowVersion.</exception>
    Task UpdateAsync(Instrument instrument, long expectedRowVersion, CancellationToken cancellationToken);
}
