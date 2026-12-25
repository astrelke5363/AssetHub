using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AssetHub.Contracts.Identity;
using DbUp;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Testcontainers.MsSql;

namespace AssetHub.IntegrationTests.Fixtures;

/*
 * Boots a real SQL Server in Docker, applies the production migration scripts to it, and
 * starts the API against it in memory.
 *
 * Nothing is stubbed below the HTTP boundary: requests go through the real routing,
 * authentication, validation filter, services, Dapper and SQL Server. The unit tests already
 * cover the logic in isolation, so what is left to prove here is that the SQL is correct and
 * the pieces are wired together.
 *
 * The container is expensive to start (roughly 20-30 seconds), so it is shared across the
 * whole test collection rather than created per test class.
 */
public sealed class ApiTestFixture : IAsyncLifetime
{
    public const string AdminEmail = "admin@assethub.local";
    public const string AdminPassword = "Integr@tionTest!1";

    private const string TestDatabaseName = "AssetHub_IntegrationTests";

    // Matches the API's own serializer settings so enums round-trip by name.
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly MsSqlContainer _sqlServer = new MsSqlBuilder()
        .WithImage("mcr.microsoft.com/mssql/server:2022-latest")
        .WithPassword("Str0ng!TestPassword")
        .Build();

    private WebApplicationFactory<Program>? _factory;

    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        await _sqlServer.StartAsync();

        /*
         * The container's own connection string points at master; the application gets its
         * own database so the migrator's EnsureDatabase step is exercised too.
         */
        ConnectionString = new SqlConnectionStringBuilder(_sqlServer.GetConnectionString())
        {
            InitialCatalog = TestDatabaseName,
            TrustServerCertificate = true
        }.ConnectionString;

        ApplyMigrations();

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            /*
             * A dedicated environment name so appsettings.Development.json - which points at
             * a developer's local SQL Server - and user secrets are not picked up.
             */
            builder.UseEnvironment("IntegrationTest");

            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:AssetHub"] = ConnectionString,

                    ["Jwt:Issuer"] = "https://assethub.tests",
                    ["Jwt:Audience"] = "assethub-tests",
                    ["Jwt:SigningKey"] = "integration-test-signing-key-at-least-32-chars",
                    ["Jwt:AccessTokenMinutes"] = "30",
                    ["Jwt:RefreshTokenDays"] = "1",

                    // Seeding gives the tests an administrator to authenticate as.
                    ["Seeding:Enabled"] = "true",
                    ["Seeding:AdminEmail"] = AdminEmail,
                    ["Seeding:AdminPassword"] = AdminPassword,

                    ["Cors:AllowedOrigins:0"] = "https://localhost:7002"
                }));

            builder.ConfigureLogging(logging => logging.SetMinimumLevel(LogLevel.Warning));
        });

        // Forces the host to build and the seeder to run, so the first test does not pay for it.
        using var warmup = _factory.CreateClient();
    }

    public async Task DisposeAsync()
    {
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }

        await _sqlServer.DisposeAsync();
    }

    // An unauthenticated client.
    public HttpClient CreateClient() =>
        (_factory ?? throw new InvalidOperationException("The fixture has not been initialized.")).CreateClient();

    // A client already carrying a bearer token for the seeded administrator.
    public Task<HttpClient> CreateAdminClientAsync() => CreateClientAsAsync(AdminEmail, AdminPassword);

    public async Task<HttpClient> CreateClientAsAsync(string email, string password)
    {
        var client = CreateClient();
        var auth = await SignInAsync(client, email, password);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return client;
    }

    public static async Task<AuthResponse> SignInAsync(HttpClient client, string email, string password)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest
        {
            Email = email,
            Password = password
        }, Json);

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<AuthResponse>(Json)
               ?? throw new InvalidOperationException("The login response was empty.");
    }

    private void ApplyMigrations()
    {
        EnsureDatabase.For.SqlDatabase(ConnectionString);

        var result = DeployChanges.To
            .SqlDatabase(ConnectionString)

            // The migrator assembly, so the tests run exactly the scripts production runs.
            .WithScriptsEmbeddedInAssembly(typeof(Migrator.Program).Assembly)
            .WithTransactionPerScript()
            .LogToConsole()
            .Build()
            .PerformUpgrade();

        if (!result.Successful)
        {
            throw new InvalidOperationException(
                $"Migrations failed on '{result.ErrorScript?.Name}': {result.Error}");
        }
    }
}

/*
 * Shares one container and one API host across every test class in the collection. Without
 * this each class would start its own SQL Server.
 */
[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiTestFixture>
{
    public const string Name = "AssetHub API";
}
