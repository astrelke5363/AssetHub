namespace AssetHub.Application.Abstractions;

/*
 * Wraps a database transaction. With Dapper there is no change tracker to flush, so this
 * exists purely to make several repository calls atomic - checking an asset out writes to 
 * both "Asset" and "AssetAssignments", and a partial write there would leave the 
 * register lying about who holds what.
 */
public interface IUnitOfWork
{
    /*
     * Runs "operation" in a transaction, rolling back if it throws. Returns the result of the operation.
     */
    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default);

    //Void overload of "ExecuteAsync{T}
    Task ExecuteAsync(Func<CancellationToken, Task> operation, CancellationToken cancellationToken = default);
}
