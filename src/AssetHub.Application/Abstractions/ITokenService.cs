using AssetHub.Domain.Entities;

namespace AssetHub.Application.Abstractions;

public interface ITokenService
{
    //Signs a short-live JWT carrying the user's id, name, email, and roles
    AccessToken CreateAccessToken(ApplicationUser user, IReadOnlyList<string> roles);

    //A cryptographically random opaque string. Returned to the client in the clear.
    string CreateRefreshToken();

    /*
     * One-way hash of a refresh token. Only the hash is persisted, so a database dump does
     * not yeild usable credentials.
     */
    string HashRefreshToken(string refreshToken);

    //How long an issued refresh token stays valid
    TimeSpan RefreshTokenLifetime { get; }
}

public sealed record AccessToken(string Value, DateTime ExpiresUtc);
