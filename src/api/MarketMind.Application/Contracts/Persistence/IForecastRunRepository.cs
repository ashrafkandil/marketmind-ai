using MarketMind.Domain.Forecasting;

namespace MarketMind.Application.Contracts.Persistence;

/// <summary>Scaffolded contract for immutable forecast runs (not implemented in the first milestone).</summary>
public interface IForecastRunRepository
{
    Task<ForecastRun?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Persists an immutable run with its points.</summary>
    Task AddAsync(ForecastRun run, IReadOnlyList<ForecastPoint> points, CancellationToken cancellationToken);
}
