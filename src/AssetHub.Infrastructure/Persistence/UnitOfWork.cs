using AssetHub.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace AssetHub.Infrastructure.Persistence;

/*
 * Runs a delegate inside a database transaction, committing on success and roling back on 
 * any exception. Nested calls join the outer transaction rather than opening a second one.
 */
internal sealed class UnitOfWork : IUnitOfWork
{
    private readonly DbSession _session;
    private readonly ILogger<UnitOfWork> _logger;

    public UnitOfWork(DbSession session, ILogger<UnitOfWork> logger)
    {
        _session = session;
        _logger = logger;
    }

    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default)
    {
        var isOuterTransaction = await _session.BeginTransactionAsync(cancellationToken);
        try
        {
            var result = await operation(cancellationToken);
            await _session.CommitTransactionAsync(cancellationToken);
            return result;
        }
        catch (Exception ex)
        {
            await _session.RollbackAsync(cancellationToken);
            if (isOuterTransaction)
            {
                _logger.LogError(ex, "Transaction rolled back: {Message}", ex.Message);
            }
            throw;
        }
    }

    public async Task ExecuteAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken = default) =>
        await ExecuteAsync(async ct =>
        {
            await operation(ct);
            return true;
        }, cancellationToken);
}
