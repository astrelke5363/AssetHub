using AssetHub.Application.Abstractions;
using AssetHub.Domain;
using AssetHub.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace AssetHub.Api.Seeding;

// Creates the first administrator
public sealed class DataSeeder
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IDateTimeProvider _clock;
    private readonly SeedOptions _options;
    private readonly ILogger<DataSeeder> _logger;

    public DataSeeder(
        UserManager<ApplicationUser> userManager,
        IDateTimeProvider clock,
        IOptions<SeedOptions> options,
        ILogger<DataSeeder> logger)
    {
        _userManager = userManager;
        _clock = clock;
        _options = options.Value;
        _logger = logger;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("Seeding is disabled");
            return;
        }

        await EnsureAdministratorAsync();
    }
    private async Task<ApplicationUser> EnsureAdministratorAsync()
    {
        var existing = await _userManager.FindByEmailAsync(_options.AdminEmail);
        if (existing is not null)
        {
            return existing;
        }

        if (string.IsNullOrWhiteSpace(_options.AdminPassword))
        {
            throw new InvalidOperationException(
                "Seeding is enabled but no admin password was provided. Set Seeding:AdminPassword.");
        }

        var admin = new ApplicationUser
        {
            UserName = _options.AdminEmail,
            Email = _options.AdminEmail,
            FullName = "System Administrator",
            Department = "IT",
            EmailConfirmed = true,
            IsActive = true,
            CreatedUtc = _clock.UtcNow
        };

        var result = await _userManager.CreateAsync(admin, _options.AdminPassword);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException("Could not create the seed administrator: " +
                string.Join(" ", result.Errors.Select(e => e.Description)));
        }

        await _userManager.AddToRoleAsync(admin, Roles.Administrator);

        _logger.LogWarning("Seeded the initial administrator {Email}. Change this password before exposing the API",
            _options.AdminEmail);

        return admin;
    }
}
