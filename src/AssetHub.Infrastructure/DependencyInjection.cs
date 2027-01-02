using AssetHub.Application.Abstractions;
using AssetHub.Domain.Entities;
using AssetHub.Infrastructure.Auth;
using AssetHub.Infrastructure.Identity;
using AssetHub.Infrastructure.Persistence;
using AssetHub.Infrastructure.Repositories;
using AssetHub.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AssetHub.Infrastructure;

public static class DependencyInjection
{
    /*
     * Wires up everything that touches the outside work: SQL Server, Dapper, Identity's
     * stores and JWT signing
     */
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        /*
         * Type handlers are global to Dapper, so registering them here - once, at composition -
         * is the only place that can guarantee it happens before the first query.
         */
        DapperTypeHandlers.Register();

        /*
         * One session (and therefore one connection) per request, shared by every repository
         * and by the Identity stores, which is what lets a use can span both in one transaction.
         * The connection string is read from the container at resolve time, not captured here.
         * Compisiton runs before every configuration source is in place - 
         * WebApplicationFactory adds its own during Build - so reading it now would freeze whatever
         * appsettings.json happened to hold, which is an empty string.
         */
        services.AddScoped(sp => new DbSession(
            ResolveConnectionString(sp.GetRequiredService<IConfiguration>()),
            sp.GetRequiredService<ILogger<DbSession>>()));

        services.AddScoped<IUnitOfWork, UnitOfWork>();

        services.AddScoped<IAssetRepository, AssetRepository>();
        services.AddScoped<IAssignmentRepository, AssignmentRepository>();
        services.AddScoped<IMaintenanceRepository, MaintenanceRepository>();
        services.AddScoped<ICategoryRepository, CategoryRepository>();
        services.AddScoped<ILocationRepository, LocationRepository>();
        services.AddScoped<IManufacturerRepository, ManufacturerRepository>();
        services.AddScoped<IAuditRepository, AuditRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();

        services.AddScoped<IAuditWriter, AuditWriter>();
        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.AddScoped<ITokenService, JwtTokenService>();

        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddIdentityCore<ApplicationUser>(options =>
        {
            options.Password.RequiredLength = 12;
            options.Password.RequireDigit = true;
            options.Password.RequireLowercase = true;
            options.Password.RequireUppercase = true;
            options.Password.RequireNonAlphanumeric = true;
            options.User.RequireUniqueEmail = true;

            /*
             * Five tries than a fifteen-minute lockout. Enough to slow crednetial stuffing
             * without letting an attacker lock a known user out at will for long.
             */
            options.Lockout.AllowedForNewUsers = true;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        })
        .AddRoles<ApplicationRole>()
        .AddUserStore<DapperUserStore>()
        .AddRoleStore<DapperRoleStore>();

        return services;
    }

    /*
     * An empty connection string is the trap here, not a missing one: appsettings.json
     * ships the key with a blank value to document its shape, so a null check alone would
     * let it through and fail much later with "The ConnectionString property has not been
     * initialized."
     */
    private static string ResolveConnectionString(IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("AssetHub");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "No connection string 'AssetHub' is not configured. Set ConnectionStrings__AssetHub, " +
                "or add it to appsettings.Development.json / user secrets when running locally.");
        }
        return connectionString;
    }
}
