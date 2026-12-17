namespace MarketMind.Application.Contracts.Persistence;

/// <summary>
/// Transaction boundary for use cases. Repositories flush their own writes,
/// so work staged between BeginTransactionAsync and CommitAsync is atomic and
/// discarded by RollbackAsync. Providers are fixed at startup; there is no
/// runtime switching mid-transaction.
/// </summary>
public interface IUnitOfWork
{
    Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken);
}

public interface IUnitOfWorkTransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken cancellationToken);

    Task RollbackAsync(CancellationToken cancellationToken);
}
