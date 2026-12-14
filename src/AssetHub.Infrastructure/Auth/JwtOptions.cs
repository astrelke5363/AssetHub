using System.ComponentModel.DataAnnotations;

namespace AssetHub.Infrastructure.Auth;

/*
 * JWT configuration, bound from the "Jwt" section and validated at startup so a missing
 * or too-short signing key fails the process rather than every request.
 */
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    [Required]
    public string Issuer { get; set; } = string.Empty;

    [Required]
    public string Audience { get; set; } = string.Empty;

    /*
     * HMAC-SHA256 signing key. 32 characters is the minimum for the algorithm to carrt its
     * norminal strength; supply it through configuration, never a checked0in default.
     */
    [Required]
    [MinLength(32, ErrorMessage = "The JWT signing key must be at least 32 characters")]
    public string SigningKey { get; set; } = string.Empty;

    [Range(1,90)]
    public int RefreshTokenDays { get; set; } = 7;

    //Short by design - revocation happens to refusing to honor the refresh token, not by waiting for it to expire.
    [Range(1,1440)]
    public int AccessTokenMinutes { get; set; } = 15;
}
