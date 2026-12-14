using Microsoft.EntityFrameworkCore.Storage;

namespace kDg.FileBaseContext.Extensions;

public class FileBaseContextTransactionManager : IDbContextTransactionManager
{
    private static readonly FileBaseContextTransaction StubTransaction = new FileBaseContextTransaction();

    public IDbContextTransaction CurrentTransaction { get; } = null;

    public IDbContextTransaction BeginTransaction()
    {
        return StubTransaction;
    }

    public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = new CancellationToken())
    {
        return Task.FromResult<IDbContextTransaction>(StubTransaction);
    }

    public void CommitTransaction()
    {
    }

    public Task CommitTransactionAsync(CancellationToken cancellationToken = new CancellationToken())
    {
        return Task.CompletedTask;
    }

    public void ResetState()
    {
    }

    public Task ResetStateAsync(CancellationToken cancellationToken = new CancellationToken())
    {
        return Task.CompletedTask;
    }

    public void RollbackTransaction()
    {
    }

    public Task RollbackTransactionAsync(CancellationToken cancellationToken = new CancellationToken())
    {
        return Task.CompletedTask;
    }
}