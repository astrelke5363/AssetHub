using System.Net;
using System.Net.Http.Json;
using AssetHub.Contracts.Identity;
using AssetHub.Domain;
using AssetHub.IntegrationTests.Fixtures;

namespace AssetHub.IntegrationTests.Endpoints;

[Collection(ApiCollection.Name)]
public class AuthenticationTests
{
    private readonly ApiTestFixture _fixture;

    public AuthenticationTests(ApiTestFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Valid_credentials_return_a_token_pair_and_the_user_with_their_roles()
    {
        var client = _fixture.CreateClient();

        var auth = await ApiTestFixture.SignInAsync(client, ApiTestFixture.AdminEmail, ApiTestFixture.AdminPassword);

        auth.AccessToken.Should().NotBeNullOrWhiteSpace();
        auth.RefreshToken.Should().NotBeNullOrWhiteSpace();
        auth.ExpiresUtc.Should().BeAfter(DateTime.UtcNow);
        auth.User.Email.Should().Be(ApiTestFixture.AdminEmail);
        auth.User.Roles.Should().Contain(Roles.Administrator);
    }

    [Fact]
    public async Task A_wrong_password_is_rejected_without_revealing_whether_the_account_exists()
    {
        var client = _fixture.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Email = ApiTestFixture.AdminEmail,
            Password = "definitely-not-the-password"
        }, ApiTestFixture.Json);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("unauthenticated");

        // The same generic message as an unknown email, so the response cannot be used to
        // enumerate accounts.
        body.Should().Contain("Email or password is incorrect.");
    }

    [Fact]
    public async Task An_unknown_email_gives_the_same_response_as_a_wrong_password()
    {
        var client = _fixture.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Email = "nobody@assethub.local",
            Password = "Whatever!Password1"
        }, ApiTestFixture.Json);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Email or password is incorrect.");
    }

    [Fact]
    public async Task A_malformed_login_is_a_validation_failure_not_an_authentication_one()
    {
        var client = _fixture.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Email = "not-an-email",
            Password = string.Empty
        }, ApiTestFixture.Json);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("validation_failed");
    }

    [Fact]
    public async Task A_refresh_token_can_be_exchanged_once_and_is_then_dead()
    {
        var client = _fixture.CreateClient();
        var original = await ApiTestFixture.SignInAsync(client, ApiTestFixture.AdminEmail, ApiTestFixture.AdminPassword);

        // First exchange succeeds and issues a new pair.
        var first = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshRequest { RefreshToken = original.RefreshToken }, ApiTestFixture.Json);

        first.StatusCode.Should().Be(HttpStatusCode.OK);

        var rotated = await first.Content.ReadFromJsonAsync<AuthResponse>(ApiTestFixture.Json);
        rotated!.RefreshToken.Should().NotBe(original.RefreshToken, "rotation must issue a new token");

        // Presenting the original again is treated as theft, not as a retry.
        var replay = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshRequest { RefreshToken = original.RefreshToken }, ApiTestFixture.Json);

        replay.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Reuse detection revokes the whole family, so the rotated token is dead too.
        var afterRevocation = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshRequest { RefreshToken = rotated.RefreshToken }, ApiTestFixture.Json);

        afterRevocation.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logging_out_revokes_the_refresh_token()
    {
        var client = _fixture.CreateClient();
        var auth = await ApiTestFixture.SignInAsync(client, ApiTestFixture.AdminEmail, ApiTestFixture.AdminPassword);

        var logout = await client.PostAsJsonAsync("/api/auth/logout",
            new RefreshRequest { RefreshToken = auth.RefreshToken }, ApiTestFixture.Json);

        logout.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var refresh = await client.PostAsJsonAsync("/api/auth/refresh",
            new RefreshRequest { RefreshToken = auth.RefreshToken }, ApiTestFixture.Json);

        refresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // The original sends these three to /health/live, which the rebuild does not have yet.
    // Any request goes through CorrelationIdMiddleware, so an unknown route (404) is used.
    private const string AnyRoute = "/no-such-route";

    [Fact]
    public async Task Every_response_carries_a_correlation_id()
    {
        var client = _fixture.CreateClient();

        var response = await client.GetAsync(AnyRoute);

        response.Headers.Should().ContainKey("X-Correlation-ID");
    }

    [Fact]
    public async Task A_caller_supplied_correlation_id_is_honored()
    {
        var client = _fixture.CreateClient();
        client.DefaultRequestHeaders.Add("X-Correlation-ID", "trace-abc-123");

        var response = await client.GetAsync(AnyRoute);

        response.Headers.GetValues("X-Correlation-ID").Should().ContainSingle().Which.Should().Be("trace-abc-123");
    }

    [Fact]
    public async Task An_abusive_correlation_id_is_replaced_rather_than_echoed()
    {
        // Header values flow into logs and audit rows, so anything unbounded or non-printable
        // is discarded in favor of a generated id.
        var client = _fixture.CreateClient();
        client.DefaultRequestHeaders.Add("X-Correlation-ID", new string('x', 500));

        var response = await client.GetAsync(AnyRoute);

        var echoed = response.Headers.GetValues("X-Correlation-ID").Single();
        echoed.Should().HaveLength(32).And.NotContain("xxxx");
    }
}
