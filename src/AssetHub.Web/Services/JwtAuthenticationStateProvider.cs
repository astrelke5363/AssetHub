using System.Security.Claims;
using System.Text.Json;
using AssetHub.Contracts.Identity;
using Microsoft.AspNetCore.Components.Authorization;

namespace AssetHub.Web.Services;

//Builds the app's AuthenticationState from the stored JWT.
public sealed class JwtAuthenticationStateProvider : AuthenticationStateProvider
{
    private static readonly AuthenticationState Anonymous = new(new ClaimsPrincipal(new ClaimsIdentity()));

    private readonly TokenStore _tokens;

    public JwtAuthenticationStateProvider(TokenStore tokens) => _tokens = tokens;

    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        var token = await _tokens.GetAccessTokenAsync();

        if (string.IsNullOrWhiteSpace(token))
        {
            return Anonymous;
        }

        var claims = ParseClaims(token);
        if(claims.Count == 0)
        {
            return Anonymous;
        }

        //"jwt" as the authentication type is what makes IsAuthenticated true.
        var identity = new ClaimsIdentity(claims, "jwt", ClaimTypes.Name, ClaimTypes.Role);
        return new AuthenticationState(new ClaimsPrincipal(identity));
    }

    //Called after sign-in so every AuthroizeView re-evaluates immediately.
    public async Task SignInAsync(AuthResponse response)
    {
        await _tokens.SaveAsync(response);
        NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
    }

    public async Task SignOutAsync()
    {
        await _tokens.ClearAsync();
        NotifyAuthenticationStateChanged(Task.FromResult(Anonymous));
    }

    /*
     * Decodeds the JWT payload. No signature check: the client has no key and no
     * verifying one - this is display data.
     */
    private static List<Claim> ParseClaims(string token)
    {
        var claims = new List<Claim>();

        var parts = token.Split('.');
        if (parts.Length != 3)
        {
            return claims;
        }

        try
        {
            var payload = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(
                DecodeBase64Url(parts[1]));

            if (payload == null)
            {
                return claims;
            }

            foreach (var (key, value) in payload)
            {
                /*
                 * Roles arrive as an array when the user has more than one, and as a bare
                 * string when they have exactly one.
                 */
                if (value.ValueKind == JsonValueKind.Array)
                {
                    claims.AddRange(value.EnumerateArray()
                        .Select(item => new Claim(MapClaimType(key), item.ToString() ?? string.Empty)));
                }
                else
                {
                    claims.Add(new Claim(MapClaimType(key), value.ToString()));
                }
            }
        }
        catch (JsonException)
        {
            /*
             * A malformed token is treated as a no token; the next API call return
             * user is sent to the login page.
             */
            return [];
        }

        return claims;
    }

    /*
     * Translates the JWT's short claim names into the URIs ClaimPrincipal.IsInRole
     * and Identity.Name look for.
     */
    private static string MapClaimType(string jwtClaimType) => jwtClaimType switch
    {
        "sub" => ClaimTypes.NameIdentifier,
        "email" => ClaimTypes.Email,
        "name" => ClaimTypes.Name,
        "role" => ClaimTypes.Role,
        "http://schemas.microsoft.com/ws/2008/06/identity/claims/role" => ClaimTypes.Role,
        _ => jwtClaimType
    };

    private static byte[] DecodeBase64Url(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');

        //Base64url strips the '=' padding; Convert.FromBase64String requires it. Add it back in.
        padded += (padded.Length % 4) switch
        {
            2 => "==",
            3 => "=",
            _ => string.Empty
        };

        return Convert.FromBase64String(padded);
    }
}
