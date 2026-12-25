using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AssetHub.Contracts.Identity;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace AssetHub.Web.Services;

//Attaches the bearer token to every outgoing request and transparently refreshes it.
public class AuthorizedHttpHandler : DelegatingHandler
{
    /*
     * Serializes refresh across concurrent requests. Without it, a page that fires four calls
     * at once would attempt four rotations, three of which would look like token reuse and
     * revoke the whole session.
     */
    private static readonly SemaphoreSlim RefreshGate = new(1, 1);

    private readonly TokenStore _tokens;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly AuthenticationStateProvider _authStateProvider;
    private readonly NavigationManager _navigation;

    public AuthorizedHttpHandler(
        TokenStore tokens,
        IHttpClientFactory httpClientFactory,
        AuthenticationStateProvider authStateProvider,
        NavigationManager navigation)
    {
        _tokens = tokens;
        _httpClientFactory = httpClientFactory;
        _authStateProvider = authStateProvider;
        _navigation = navigation;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        /*
         * The auth endpoints must not carry a token, or a refresh with an expired access
         * token would recurse straight back into here.
         */
        var isAuthEndpoint = request.RequestUri?.AbsolutePath.Contains("/api/auth",
            StringComparison.OrdinalIgnoreCase) == true
            && !request.RequestUri.AbsolutePath.EndsWith("change-password", StringComparison.OrdinalIgnoreCase);

        if (isAuthEndpoint)
        {
            return await base.SendAsync(request, cancellationToken);
        }

        if (await _tokens.IsAccessTokenExpiringAsync())
        {
            await TryRefreshAsync(cancellationToken);
        }

        await AttachTokenAsync(request);

        var response = await base.SendAsync(request, cancellationToken);

        if (response.StatusCode != HttpStatusCode.Unauthorized)
        {
            return response;
        }

        /*
         * One retry only. A second 401 after a successful refresh means the problem is not 
         * the token, and looping would just hammer the API.
         */
        response.Dispose();

        if (!await TryRefreshAsync(cancellationToken))
        {
            await SignOutAndRedirectAsync();
            return new HttpResponseMessage(HttpStatusCode.Unauthorized) { RequestMessage = request };
        }

        var retry = await CloneAsync(request);
        await AttachTokenAsync(retry);
        return await base.SendAsync(retry, cancellationToken);
    }

    private async Task AttachTokenAsync(HttpRequestMessage request)
    {
        var token = await _tokens.GetAccessTokenAsync();

        if (!string.IsNullOrWhiteSpace(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
    }

    private async Task<bool> TryRefreshAsync(CancellationToken cancellationToken)
    {
        await RefreshGate.WaitAsync(cancellationToken);
        try
        {
            // Another request may have refreshed while this one waited on the gate.
            if (!await _tokens.IsAccessTokenExpiringAsync())
            {
                return true;
            }

            var refreshToken = await _tokens.GetRefreshTokenAsync();
            if (string.IsNullOrWhiteSpace(refreshToken))
            {
                return false;
            }

            /*
             * A bare client, not the one this handler is attached to - going through this
             * handler would recurse back into here and deadlock on the gate.
             */
            var client = _httpClientFactory.CreateClient(ApiClient.UnauthenticatedClientName);

            var response = await client.PostAsJsonAsync(
                "api/auth/refresh",
                new RefreshRequest { RefreshToken = refreshToken },
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return false;
            }

            var payload = await response.Content.ReadFromJsonAsync<AuthResponse>(cancellationToken: cancellationToken);
            if (payload is null)
            {
                return false;
            }

            await _tokens.SaveAsync(payload);
            return true;
        }
        catch (HttpRequestException)
        {
            /*
             * The API is unreachable. Not an auth failure, so the caller's own request is left 
             * to fail on its own terms rather than signing the user out.
             */
            return false;
        }
        finally
        {
            RefreshGate.Release();
        }
    }

    private async Task SignOutAndRedirectAsync()
    {
        if (_authStateProvider is JwtAuthenticationStateProvider provider)
        {
            await provider.SignOutAsync();
        }

        var returnUrl = Uri.EscapeDataString(_navigation.ToBaseRelativePath(_navigation.Uri.ToString()));
        _navigation.NavigateTo($"login?returnUrl={returnUrl}", forceLoad: false);
    }

    /*
     * An HttpRequestMessage cannot be sent twice, so the retry needs a copy. The body
     * is buffered because the orignal stream has already been consumed.
     */
    private static async Task<HttpRequestMessage> CloneAsync(HttpRequestMessage request)
    {
        var clone = new HttpRequestMessage(request.Method, request.RequestUri)
        {
            Version = request.Version
        };

        if (request.Content is not null)
        {
            var bytes = await request.Content.ReadAsByteArrayAsync();
            clone.Content = new ByteArrayContent(bytes);

            foreach (var header in request.Content.Headers)
            {
                clone.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        foreach (var header in request.Headers)
        {
            clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        foreach (var option in request.Options)
        {
            clone.Options.TryAdd(option.Key, option.Value);
        }
        return clone;
    }
}
