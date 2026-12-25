using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AssetHub.Contracts.Identity;

namespace AssetHub.Web.Services;

//The single place the client talks to the API.
public sealed class ApiClient
{
    //Named client with no auth handler, used by the refresh flow.
    public const string UnauthenticatedClientName = "assethub-anonymous";
    //Named client with the bearer token and refresh handler attached.
    public const string AuthenticatedClientName = "assethub";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        //Matches the API's JsonStringEnumConverter, so AssetStatus round-trips by name.
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly HttpClient _http;

    public ApiClient(HttpClient http) => _http = http;


    public Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct = default) =>
        PostAsync<LoginRequest, AuthResponse>("api/auth/login", request, ct);

    public Task LogoutAsync(string refreshToken, CancellationToken ct = default) =>
        PostAsync("api/auth/logout", new RefreshRequest { RefreshToken = refreshToken }, ct);

    public Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct = default) =>
        PostAsync("api/auth/change-password", request, ct);

    private async Task<TResponse> PostAsync<TRequest, TResponse>(string url, TRequest body, CancellationToken ct)
    {
        var response = await _http.PostAsJsonAsync(url, body, JsonOptions, ct);
        return await ReadAsync<TResponse>(response, ct);
    }

    private async Task PostAsync<TRequest>(string url, TRequest body, CancellationToken ct)
    {
        var response = await _http.PostAsJsonAsync(url, body, JsonOptions, ct);
        await EnsureSuccessAsync(response, ct);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        await EnsureSuccessAsync(response, ct);

        var value = await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct);

        return value ?? throw new ApiException(
            response.StatusCode,
            "The server returned an empty response where data was expected.");
    }

    /*
     * Turns a non-success response into an ApiException carrying the ProblemDetails
     * message. Falling back to the status code only happens when the body is not ProblemDetails.
     */
    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if(response.IsSuccessStatusCode)
        {
            return;
        }

        string? detail = null;
        string? errorCode = null;
        string? correlationId = null;
        Dictionary<string, string[]>? errors = null;

        try
        {
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var root = document.RootElement;

            if (root.TryGetProperty("detail", out var detailElement))
            {
                detail = detailElement.GetString();
            }

            if (root.TryGetProperty("title", out var titleElement))
            {
                detail ??= titleElement.GetString();
            }

            if(root.TryGetProperty("errorCode", out var errorCodeElement))
            {
                errorCode = errorCodeElement.GetString();
            }

            if (root.TryGetProperty("correlationId", out var correlationIdElement))
            {
                correlationId = correlationIdElement.GetString();
            }

            if (root.TryGetProperty("errors", out var errorsElement) && errorsElement.ValueKind == JsonValueKind.Object)
            {
                errors = errorsElement.EnumerateObject().ToDictionary(
                        property => property.Name,
                        property => property.Value.EnumerateArray().Select(v => v.GetString() ?? string.Empty).ToArray()
                    );
                /*
                 * The generic "one or more validation errors occurred" title is not useful to the user, and is not what 
                 * we want to show in a toast; the first field message actually tells the user what to fix
                 */
                detail = errors.Values.FirstOrDefault()?.FirstOrDefault() ?? detail;
            }
        }
        catch (JsonException)
        {
            /*
             * Not a ProblemDetails body - an nginx error page, say. Fall through to the
             * status-based message below
             */
        }

        throw new ApiException(
            response.StatusCode,
            detail ?? DefaultMessageFor(response.StatusCode),
            errorCode,
            errors,
            correlationId);
    }

    private static string DefaultMessageFor(HttpStatusCode statusCode) => statusCode switch
    {
        HttpStatusCode.Unauthorized => "Your session has expired. Please sign in again.",
        HttpStatusCode.Forbidden => "You do not have permission to do that.",
        HttpStatusCode.NotFound => "That record no longer exists.",
        HttpStatusCode.Conflict => "That change conflicts with the current state.",
        HttpStatusCode.ServiceUnavailable => "The service is temporarily unavailable. Try again shortly.",
        _ => $"The request failed ({(int)statusCode})."
    };
}
