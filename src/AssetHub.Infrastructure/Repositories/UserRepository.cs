using AssetHub.Application.Abstractions;
using AssetHub.Domain.Entities;
using AssetHub.Infrastructure.Persistence;
using Dapper;

namespace AssetHub.Infrastructure.Repositories;

internal sealed class UserRepository : DapperRepositoryBase, IUserRepository
{
    public UserRepository(DbSession session) : base(session)
    {
    }

    public async Task RecordLoginAsync(Guid id, DateTime whenUtc, CancellationToken cancellationToken = default)
    {
        const string sql = "UPDATE dbo.Users SET LastLoginUtc = @WhenUtc WHERE Id = @Id;";

        var connection = await ConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(await CommandAsync(sql, new {Id = id, WhenUtc = whenUtc}, cancellationToken: cancellationToken));
    }
}

internal sealed class RefreshTokenRepository: DapperRepositoryBase, IRefreshTokenRepository
{
    public RefreshTokenRepository(DbSession session) : base(session)
    {
    }

    public async Task InsertAsync(RefreshToken token, CancellationToken cancellationToken = default)
    {
        const string sql = """
            INSERT INTO dbo.RefreshTokens (UserId, TokenHash, ExpiresUtc, CreatedUtc, CreatedByIp)
            VALUES (@UserId, @TokenHash, @ExpiresUtc, @CreatedUtc, @CreatedByIp);
            """;

        var connection = await ConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(await CommandAsync(sql, token, cancellationToken));
    }

    public async Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT Id, UserId, TokenHash, ExpiresUtc, CreatedUtc, CreatedByIp, RevokedUtc, ReplacedByTokenHash
            FROM dbo.RefreshTokens
            WHERE TokenHash = @TokenHash;
            """;

        var connection = await ConnectionAsync(cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<RefreshToken>(await CommandAsync(sql, new {TokenHash = tokenHash}, cancellationToken));
    }

    public async Task RevokeAsync(long id, DateTime revokedUtc, string? replacedByHash, CancellationToken cancellationToken = default)
    {
        /*
         * RemovedUtc IS NULL makes it so replaying the same refresh
         * cannot overwrite the successor recorded by the first one
         */
        const string sql = """
            UPDATE dbo.RefreshTokens
            SET RevokedUtc = @RevokedUtc, ReplacedByTokenHash = @ReplacedByHash
            WHERE Id = @Id AND RevokedUtc IS NULL;
            """;

        var connection = await ConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(await CommandAsync(
            sql,
            new { Id = id, RevokedUtc = revokedUtc, ReplacedByHash = replacedByHash },
            cancellationToken));
    }

    public async Task RevokeAllForUserAsync(Guid userId, DateTime revokedUtc, CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE dbo.RefreshTokens
            SET RevokedUtc = @RevokedUtc
            WHERE UserId = @UserId AND RevokedUtc IS NULL;
            """;

        var connection = await ConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(await CommandAsync(
            sql,
            new { UserId = userId, RevokedUtc = revokedUtc },
            cancellationToken));
    }
}
