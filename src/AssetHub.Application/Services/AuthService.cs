using AssetHub.Application.Abstractions;
using AssetHub.Contracts.Identity;
using AssetHub.Domain.Entities;
using AssetHub.Domain.Enums;
using AssetHub.Domain.Exceptions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace AssetHub.Application.Services;
public interface IAuthService
{
    Task<AuthResponse> LoginAsync(LoginRequest request, string? clientIp, CancellationToken cancellationToken = default);

    Task<AuthResponse> RefreshAsync(RefreshRequest request, string? clientIp, CancellationToken cancellationToken = default);

    Task LogoutAsync(RefreshRequest request, CancellationToken cancellationToken = default);

    Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken cancellationToken = default);
}

public sealed class AuthService : IAuthService
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ITokenService _tokens;
    private readonly IRefreshTokenRepository _refreshTokens;
    private readonly IUserRepository _users;
    private readonly IAuditWriter _audit;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        UserManager<ApplicationUser> userManager,
        ITokenService tokens,
        IRefreshTokenRepository refreshTokens,
        IUserRepository users,
        IAuditWriter audit,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IDateTimeProvider clock,
        ILogger<AuthService> logger)
    {
        _userManager = userManager;
        _tokens = tokens;
        _refreshTokens = refreshTokens;
        _users = users;
        _audit = audit;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
        _logger = logger;
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, string? clientIp, CancellationToken cancellationToken = default)
    {
        var user = await _userManager.FindByNameAsync(request.Email);

        /*
         * Every failure below throws the same exception with the same message, so
         * bodies cannot be used to tell "no such user" from "wrong password".
         */
        if (user == null)
        {
            _logger.LogWarning("Login failed for unknown Email {Email} from {ClientIp}", request.Email, clientIp);
            throw new InvalidCredentialsException();
        }

        if (!user.IsActive)
        {
            _logger.LogWarning("Login failed for inactive user {Email} from {ClientIp}", request.Email, clientIp);
            throw new InvalidCredentialsException();
        }

        if (await _userManager.IsLockedOutAsync(user))
        {
            _logger.LogWarning("Login attempt for locked-out user {UserId}", user.Id);
            throw new InvalidCredentialsException("This account is temporarily locked. Try again later.");
        }

        if (!await _userManager.CheckPasswordAsync(user, request.Password))
        {
            //Increments the failure count and locks the account once the threshold is reached. The lockout duration is configured in the Identity options.
            await _userManager.AccessFailedAsync(user);
            _logger.LogWarning("Failed password atempt for {UserId} from {ClientIp}", user.Id, clientIp);
            throw new InvalidCredentialsException();
        }

        await _userManager.ResetAccessFailedCountAsync(user);

        var roles = (await _userManager.GetRolesAsync(user)).ToList();
        var now = _clock.UtcNow;

        var response = await _unitOfWork.ExecuteAsync(async ct =>
        {
            var issued = await IssueTokenAsync(user, roles, clientIp, ct);
            await _users.RecordLoginAsync(user.Id, now, ct);

            await _audit.WriteAsync("User", user.Id.ToString(), AuditAction.LoggedIn,
                $"{user.FullName} signed in", new { ClientIp = clientIp }, ct);

            return issued;
        }, cancellationToken);

        _logger.LogInformation("User {UserId} signed in from {ClientIp}", user.Id, clientIp);
        return response;
    }

    public async Task<AuthResponse> RefreshAsync(RefreshRequest request, string? clientIp, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            throw new InvalidCredentialsException("A refresh token is required.");
        }

        var hash = _tokens.HashRefreshToken(request.RefreshToken);
        var stored = await _refreshTokens.GetByHashAsync(hash, cancellationToken)
            ?? throw new InvalidCredentialsException("Invalid refresh token.");
        var now = _clock.UtcNow;

        if (stored.RevokedUtc is not null)
        {
            /*
             * Reuse of rotated token means the token leaked. Kil the whole family. 
             * Revoke all tokens for this user and log the event.
             */
            _logger.LogWarning("Refresh token reuse detected for user {UserId} from {ClientIp}; revoking all sessions", stored.UserId, clientIp);

            await _refreshTokens.RevokeAllForUserAsync(stored.UserId, now, cancellationToken);
            throw new InvalidCredentialsException("That refresh token is not valid");
        }

        if(!stored.IsActive(now))
        {
            throw new InvalidCredentialsException("That refresh token has expired");
        }

        var user = await _userManager.FindByIdAsync(stored.UserId.ToString());
        if (user is null || !user.IsActive)
        {
            throw new InvalidCredentialsException("That refresh token is not valid");
        }

        var roles = (await _userManager.GetRolesAsync(user)).ToList();

        return await _unitOfWork.ExecuteAsync(async ct =>
        {
            var issued = await IssueTokenAsync(user, roles, clientIp, ct);
            await _refreshTokens.RevokeAsync(stored.Id, now, _tokens.HashRefreshToken(issued.RefreshToken), ct);
            return issued;
        }, cancellationToken);
    }

    public async Task LogoutAsync(RefreshRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return;
        }
        var hash = _tokens.HashRefreshToken(request.RefreshToken);
        var stored = await _refreshTokens.GetByHashAsync(hash, cancellationToken);
        if (stored is null)
        {
            //Nothing to revoke. Logging out an unkown token is not an error worth surfacing.
            return;
        }
        await _refreshTokens.RevokeAsync(stored.Id, _clock.UtcNow, null, cancellationToken);
        _logger.LogInformation("User {UserId} signed out", stored.UserId);
    }

    public async Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.RequireUserId();
        var user = await _userManager.FindByIdAsync(userId.ToString())
            ?? throw new NotFoundException("User", userId);
      
        var result = await _userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);

        if (!result.Succeeded)
        {
            var reasons = string.Join("; ", result.Errors.Select(e => e.Description));
            throw new BusinessRuleViolationException("user.password.change_failed", reasons);
        }

        /*
         * Changing the password retoates the security stamp; dropping the refresh tokens too
         * means "change my password" actually signs other devices out.
         */
        await _refreshTokens.RevokeAllForUserAsync(user.Id, _clock.UtcNow, cancellationToken);

        _logger.LogInformation("User {UserId} changed their password; all sessions revoked", user.Id);
    }

    private async Task<AuthResponse> IssueTokenAsync(ApplicationUser user, IReadOnlyList<string> roles, string? clientIp, CancellationToken cancellationToken)
    {
        var accessToken = _tokens.CreateAccessToken(user, roles);
        var refreshToken = _tokens.CreateRefreshToken();
        var now = _clock.UtcNow;

        await _refreshTokens.InsertAsync(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = _tokens.HashRefreshToken(refreshToken),
            CreatedUtc = now,
            ExpiresUtc = now.Add(_tokens.RefreshTokenLifetime),
            CreatedByIp = clientIp
        }, cancellationToken);

        return new AuthResponse
        {
            AccessToken = accessToken.Value,
            RefreshToken = refreshToken,
            ExpiresUtc = accessToken.ExpiresUtc,
            User = new UserDto
            {
                Id = user.Id,
                Email = user.Email,
                FullName = user.FullName,
                Department = user.Department,
                IsActive = user.IsActive,
                Roles = roles,
                LastLoginUtc = user.LastLoginUtc
            }
        };
    }
}
