namespace AssetHub.Contracts.Identity;
public sealed record LoginRequest
{
    public string Email { get; init; } = string.Empty;
    public string Password { get; init; } = string.Empty;
}

public sealed record RefreshRequest
{
    public string RefreshToken { get; init; } = string.Empty;
}

/*
 * Issued on login and on refresh. The access token is short-lived; the refresh token is
 * single-use and rotates on every exchange.
 */
public sealed record AuthResponse
{
    public string AccessToken { get; init; } = string.Empty;
    public string RefreshToken { get; init; } = string.Empty;
    public DateTime ExpiresUtc { get; init; }
    public UserDto User { get; init; } = new();
}

public sealed record UserDto
{
    public Guid Id { get; init; }
    public string Email { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public string? Department { get; init; }
    public bool IsActive { get; init; } = true;
    public IReadOnlyList<string> Roles { get; init; } = [];
    public DateTime? LastLoginUtc { get; init; }
}

public sealed record ChangePasswordRequest
{
    public string CurrentPassword { get; init; } = string.Empty;
    public string NewPassword { get; init; } = string.Empty;
}
