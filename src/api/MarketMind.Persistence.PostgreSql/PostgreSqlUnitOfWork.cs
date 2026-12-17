using MarketMind.Application.Contracts.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace MarketMind.Persistence.PostgreSql;

internal sealed class PostgreSqlUnitOfWork : IUnitOfWork
{
    private readonly MarketMindDbContext _db;

    public PostgreSqlUnitOfWork(MarketMindDbContext db)
    {
        _db = db;
    }

    public async Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken)
    {
        var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        return new EfUnitOfWorkTransaction(transaction);
    }

    private sealed class EfUnitOfWorkTransaction : IUnitOfWorkTransaction
    {
        private readonly IDbContextTransaction _transaction;
        private bool _completed;

        public EfUnitOfWorkTransaction(IDbContextTransaction transaction)
        {
            _transaction = transaction;
        }

        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            await _transaction.CommitAsync(cancellationToken);
            _completed = true;
        }

        public async Task RollbackAsync(CancellationToken cancellationToken)
        {
            if (!_completed)
            {
                await _transaction.RollbackAsync(cancellationToken);
                _completed = true;
            }
        }

        public async ValueTask DisposeAsync()
        {
            // Disposing an uncommitted EF transaction rolls it back.
            await _transaction.DisposeAsync();
        }
    }
}
