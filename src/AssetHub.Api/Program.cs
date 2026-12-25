using System.Text.Json.Serialization;
using AssetHub.Api.ErrorHandling;
using AssetHub.Api.Filters;
using AssetHub.Api.Middleware;
using AssetHub.Api.Security;
using AssetHub.Api.Seeding;
using AssetHub.Application;
using AssetHub.Application.Abstractions;
using AssetHub.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.OpenApi.Models;
using Serilog;

/*
 * Bootstrap logger: covers failures during startup, before configuration has been read
 * and the real sink configuration is known. Without it a crash in Build() logs nowhere.
 */
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Host.UseSerilog((context, services, configuration) => configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .Enrich.WithProperty("Application", "AssetHub.Api"));

    // ---- Services --------------------------------------------------------------------
    builder.Services
        .AddControllers(options =>
        {
            options.Filters.Add<ValidationFilter>();
        })
        .AddJsonOptions(options =>
        {
            /*
             * Enums travel as names. Numbers would make the API opaque and would break
             * silently the day someone renumbers an enum.
             */
            options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
            options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        });

    /*
     * ProblemDetails for every error response, including the ones the framework produces
     * (404 for an unmatched route, 415 for a bad content type) rather than only the ones 
     * we throw ourselves.
     */
    builder.Services.AddProblemDetails(options =>
        options.CustomizeProblemDetails = context =>
        {
            context.ProblemDetails.Instance ??= context.HttpContext.Request.Path;
            context.ProblemDetails.Extensions.TryAdd(
                "correlationId",
                context.HttpContext.Items[CorrelationIdMiddleware.ItemKey] ??
                    context.HttpContext.TraceIdentifier);
        });

    builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

    builder.Services.AddHttpContextAccessor();

    builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();

    builder.Services.AddApplication();
    builder.Services.AddInfrastructure(builder.Configuration);

    // ---- Authentication and authorization ---------------------------------------------

    /*
     * The scheme is registered here; its options are built by ConfigureJwtBearerOptions once
     * configuartion is complete. See that class for why this is not an inline lambda.
     */
    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
    builder.Services.ConfigureOptions<ConfigureJwtBearerOptions>();

    builder.Services.AddAuthorizationBuilder().AddAssetHubPolicies();

    // ---- CORS -------------------------------------------------------------------------

    const string WebClientCorsPolicy = "web-client";

    builder.Services.AddCors(options => options.AddPolicy(WebClientCorsPolicy, policy =>
    {
        /*
         * Read inside the delegate, which runs when CorsOptions is first resolved - by 
         * then every configuration source is registered. Reading it during composition would 
         * bake in whatever appsettings.json held at that point.
         */
        var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

        /*
         * An explicit origin list, never AllowAnyOrigin: the WebAssembly client 
         * is served from a different origin than the API, and we want to make 
         * sure that only the client can call the API.
         */
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .WithExposedHeaders(CorrelationIdMiddleware.HeaderName, "X-Token-Expired");
    }));

    // ---- OpenAPI ----------------------------------------------------------------------

    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options =>
    {
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "AssetHub API",
        Version = "v1",
        Description = "The AssetHub API provides endpoints for managing assets, users, and related resources."
    });

    var scheme = new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Paste the accessToken from POST /api/auth/login. Swagger adds the Bearer prefix.",
        Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
    };

    options.AddSecurityDefinition("Bearer", scheme);
    options.AddSecurityRequirement( new OpenApiSecurityRequirement { [scheme] = [] });
    });

    builder.Services.Configure<SeedOptions>(builder.Configuration.GetSection(SeedOptions.SectionName));
    builder.Services.AddScoped<DataSeeder>();

    // ---- Pipeline ---------------------------------------------------------------------

    var app = builder.Build();

    // First in the pipeline so every later log line and error response carries the id.
    app.UseMiddleware<CorrelationIdMiddleware>();

    /*
     * Converts anything unhandled into ProblemDetails via GlobalExceptionHandler, and logs it. 
     * Must be before UseStatusCodePages so that 404s and 415s are also converted.
     */
    app.UseExceptionHandler();

    // Framework-generated bare status codes (404, 405, 415) get a ProblemDetails body too.
    app.UseStatusCodePages();

    app.UseSerilogRequestLogging(options =>
    {
        options.MessageTemplate =
            "{RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000} ms";

        options.EnrichDiagnosticContext = (diagnostic, context) =>
        {
            diagnostic.Set("RequestHost", context.Request.Host.Value);
            diagnostic.Set("UserId", context.User.Identity?.IsAuthenticated == true
                ? context.RequestServices.GetRequiredService<ICurrentUser>().UserId
                : null);
        };
    });

    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint("/swagger/v1/swagger.json", "AssetHub API v1");
            options.DocumentTitle = "AssetHub.API";
        });
    }
    else
    {
        /*
         * In containers TLS terminates at the ingress, so HSTS is announced by the redirect
         * is left to the proxy.
         */
        app.UseHsts();
    }

    app.UseCors(WebClientCorsPolicy);

    app.UseAuthentication();
    app.UseAuthorization();

    app.MapControllers();

    /*
     *  Creates the admin account. Schema migration is the migrator's job;
     *  running it here would race between replicas.
     */
    await using (var scope = app.Services.CreateAsyncScope())
    {
        await scope.ServiceProvider.GetRequiredService<DataSeeder>().SeedAsync();
    }

    Log.Information("AssetHub API starting in {Environment}", app.Environment.EnvironmentName);
    await app.RunAsync();

    return 0;
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "AssetHub API terminated unexpectedly");
    return 1;
}
finally
{
    Log.CloseAndFlushAsync();
}

/*
 * Exposed so WebApplicationFactory<Program> in the integration tests 
 * can find the entry point. The class is partial so the test project 
 * can add a method to it that returns the WebApplication instance.
 */
public partial class Program;
