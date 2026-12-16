using AssetHub.Contracts.Identity;
using Blazored.LocalStorage;

namespace AssetHub.Web.Services;

// Persists the token pair in browser local storage so a refresh does not sign the user out.
public sealed class TokenStore
{
    private const string AccessTokenKey = "assethub.accessToken";
    private const string RefreshTokenKey = "assethub.refreshToken";
    private const string ExpiryKey = "assethub.expiresUtc";

    private readonly ILocalStorageService _storage;

    public TokenStore(ILocalStorageService storage) => _storage = storage;

    public async Task<string?> GetAccessTokenAsync() =>
        await _storage.GetItemAsStringAsync(AccessTokenKey);

    public async Task<string?> GetRefreshTokenAsync() =>
        await _storage.GetItemAsStringAsync(RefreshTokenKey);

    public async Task<bool> IsAccessTokenExpiringAsync()
    {
        var raw = await _storage.GetItemAsStringAsync(ExpiryKey);

        if (!DateTime.TryParse(raw, null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime expiresUtc))
        {
            return true;
        }


        return expiresUtc <= DateTime.UtcNow.AddMinutes(1);
    }

    public async Task SaveAsync(AuthResponse response)
    {
        await _storage.SetItemAsStringAsync(AccessTokenKey, response.AccessToken);
        await _storage.SetItemAsStringAsync(RefreshTokenKey, response.RefreshToken);
        await _storage.SetItemAsStringAsync(ExpiryKey, response.ExpiresUtc.ToString("o"));
    }

    public async Task ClearAsync()
    {
        await _storage.RemoveItemAsync(AccessTokenKey);
        await _storage.RemoveItemAsync(RefreshTokenKey);
        await _storage.RemoveItemAsync(ExpiryKey);
    }
}
