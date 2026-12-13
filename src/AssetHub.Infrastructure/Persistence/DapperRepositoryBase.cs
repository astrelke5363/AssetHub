using Dapper;
using Microsoft.Data.SqlClient;

namespace AssetHub.Infrastructure.Persistence;

/*
 * Shared plumbing for the Dapper repositories: get the scoped connection and build a
 * "CommandDefinition" that carries the existing transaction and cancellation token.
 */
internal abstract class DapperRepositoryBase
{
    protected DapperRepositoryBase(DbSession session) => Session = session;

    protected DbSession Session { get; }

    protected Task<SqlConnection> ConnectionAsync(CancellationToken cancellationToken = default) =>
        Session.GetConnectionAsync(cancellationToken);

    protected async Task<CommandDefinition> CommandAsync(
        string sql,
        object? parameters,
        CancellationToken cancellationToken)
    {
        await ConnectionAsync(cancellationToken);

        return new CommandDefinition(
            commandText: sql,
            parameters: parameters,
            transaction: Session.Transaction,
            cancellationToken: cancellationToken);
    }


    /*
     * Resolves a client-supplied sort column against an allow-list. Order-by can be abused to inject arbitrary SQL, 
     * so only allow known columns. If the client supplied column is not in the allow-list, return the fallback.
     */
    protected static string ResolveSortColumn(
        string? requested,
        IReadOnlyDictionary<string, string> allowed,
        string fallback)
    {
        if (string.IsNullOrWhiteSpace(requested)) return fallback;

        return allowed.TryGetValue(requested, out var resolved) ? resolved : fallback;
    }

    protected static string SortDirection(bool descending) => descending ? "DESC" : "ASC";
}
