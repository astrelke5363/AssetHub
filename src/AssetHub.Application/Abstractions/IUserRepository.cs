using AssetHub.Domain.Entities;

namespace AssetHub.Application.Abstractions;

/*
 * Repository for user data that is not handled by the Identity framework, such as last login time.
 */
public interface IUserRepository
{
    Task RecordLoginAsync(Guid id, DateTime whenUtc, CancellationToken cancellationToken = default);
}

//Storage for hashed refresh tokens, including rotation and revocation. The refresh token is single-use, so it must be stored in order to prevent reuse.
public interface IRefreshTokenRepository
{
    Task InsertAsync(RefreshToken token, CancellationToken cancellationToken = default);

    Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    Task RevokeAsync(long id, DateTime revokedUtc, string? replacedByHash, CancellationToken cancellationToken = default);

    Task RevokeAllForUserAsync(Guid userId, DateTime revokedUtc, CancellationToken cancellationToken = default);
}
