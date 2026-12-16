using AssetHub.Web;
using AssetHub.Web.Services;
using Blazored.LocalStorage;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using MudBlazor;
using MudBlazor.Services;


var builder = WebAssemblyHostBuilder.CreateDefault(args);

builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

//wwwroot/appsettings.json is fetched at startup. The container entrypoint rewrites it, so one
//built image can be pointed at any environment without a rebuild.
var apiBaseUrl = builder.Configuration["ApiBaseUrl"];

if (string.IsNullOrWhiteSpace(apiBaseUrl))
{
    //Same-origin fallback: covers the case where the API is servered behind the same host.
    apiBaseUrl = builder.HostEnvironment.BaseAddress;
}

builder.Services.AddBlazoredLocalStorage();

builder.Services.AddMudServices(config =>
{
    config.SnackbarConfiguration.PositionClass = Defaults.Classes.Position.BottomRight;
    config.SnackbarConfiguration.PreventDuplicates = true;
    config.SnackbarConfiguration.NewestOnTop = true;
    config.SnackbarConfiguration.VisibleStateDuration = 5000;
});

builder.Services.AddScoped<TokenStore>();
builder.Services.AddScoped<JwtAuthenticationStateProvider>();

/*
 * Both registration resolve the same scoped instance: components consume the framework's 
 * AuthenticationStateProvider. CascadingAuthenticationState and AuthorizeView ask for the 
 * base AuthenticationStateProvider type, so the app would fail at startup with "There is 
 * no registered service of type AuthenticationStateProvider" without the following registration
 */
builder.Services.AddScoped<AuthenticationStateProvider>(sp =>
    sp.GetRequiredService<JwtAuthenticationStateProvider>());

builder.Services.AddAuthorizationCore();

builder.Services.AddTransient<AuthorizedHttpHandler>();

/*
 * The plain client is used by the token-refresh path, which must not go through the
 * handler that triggers refresh.
 */
builder.Services.AddHttpClient(ApiClient.UnauthenticatedClientName, client =>
    client.BaseAddress = new Uri(apiBaseUrl));

builder.Services
    .AddHttpClient(ApiClient.AuthenticatedClientName, client =>
    client.BaseAddress = new Uri(apiBaseUrl))
    .AddHttpMessageHandler<AuthorizedHttpHandler>();

builder.Services.AddScoped(sp => new ApiClient(
    sp.GetRequiredService<IHttpClientFactory>().CreateClient(ApiClient.AuthenticatedClientName)));

await builder.Build().RunAsync();
