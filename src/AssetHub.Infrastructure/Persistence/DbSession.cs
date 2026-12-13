using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace AssetHub.Infrastructure.Persistence;

// One connection per request, shared by every repository resolved in that scope.

internal sealed class DbSession : IAsyncDisposable, IDisposable
{
    private readonly string _connectionString;
    private readonly ILogger<DbSession> _logger;
    private SqlConnection? _connection;

    /*
     * Depth conter for nested "ExecuteAsync" calls. A service that calls another
     * service should join the outer trasnaction, not start a second one - SQL Server's
     * nested transactions do not rol back independently, so trying would be a trap.
     */
    private int _transactionDepth;

    public DbSession(string connectionString, ILogger<DbSession> logger)
    {
        _connectionString = connectionString;
        _logger = logger;
    }

    public SqlTransaction? Transaction { get; private set; }

    public bool InTransaction => Transaction is not null;

    public async Task<SqlConnection> GetConnectionAsync(CancellationToken cancellationToken = default)
    {
        if (_connection is null)
        {
            _connection = new SqlConnection(_connectionString);
            await _connection.OpenAsync(cancellationToken);
            _logger.LogDebug("Opened SQL connection {ClientConnectionId}", _connection.ClientConnectionId);
        }
        else if (_connection.State != ConnectionState.Open)
        {
            /*
             * A connection killed mid-request (failover, idle timeout) has to be reopened
             * rather than handed to Dapper in a broken state.
             */
            await _connection.OpenAsync(cancellationToken);
        }

        return _connection;
    }

    //Starts a transaction, or joins the one already running
    public async Task<bool> BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        var connection = await GetConnectionAsync(cancellationToken);

        _transactionDepth++;

        if (Transaction is not null)
        {
            return false; //Joined an existing transaction; the outermost caller
        }

        Transaction =  (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        return true;
    }

    public async Task CommitTransactionAsync(CancellationToken cancellationToken = default)
    {
        _transactionDepth--;

        if(_transactionDepth > 0 || Transaction is null)
        {
            return; //An inner scope finished; the outmost one still owns the commit
        }

        await Transaction.CommitAsync(cancellationToken);
        await DisposeTransactionAsync();
    }

    /*
     * Rolls the whole transaction bak regardless of depth. Once any nested step has failed
     * there is no partial outcome worth keeping
     */
    public async Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        _transactionDepth = 0;

        if (Transaction is null)
        {
            return; //No transaction to roll back
        }

        try
        {
            await Transaction.RollbackAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            /*
             * A rollback that itself fails usually means the connection is already gone. Log
             * it and move on - rethrowing here would mask the original failure.
             */
            _logger.LogWarning(ex, "Failed to roll back transaction; the connection may already be closed");
        }
        finally
        {
            await DisposeTransactionAsync();
        }
    }

    private async Task DisposeTransactionAsync()
    {
        if (Transaction is not null)
        {
            await Transaction.DisposeAsync();
            Transaction = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        // An open transaction at scope teardown means the request failed before
        if (Transaction is not null)
        {
            _logger.LogWarning("Disposing DbSession with an open transaction; rolling back");
            await RollbackAsync(CancellationToken.None);
        }

        if (_connection is not null)
        {
            await _connection.DisposeAsync();
            _connection = null;
        }
    }

    public void Dispose()
    {
        DisposeAsync().AsTask().GetAwaiter().GetResult();
    }   
}
