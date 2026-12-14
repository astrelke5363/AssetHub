using AssetHub.Domain.Entities;
using AssetHub.Infrastructure.Persistence;
using Dapper;
using Microsoft.AspNetCore.Identity;

namespace AssetHub.Infrastructure.Identity;

// An ASP.NET Core Identity user store implemented over Dapper.
internal sealed class DapperUserStore :
    IUserStore<ApplicationUser>,
    IUserPasswordStore<ApplicationUser>,
    IUserEmailStore<ApplicationUser>,
    IUserSecurityStampStore<ApplicationUser>,
    IUserRoleStore<ApplicationUser>,
    IUserLockoutStore<ApplicationUser>
{
    private const string SelectColumns = """
        Id, UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed,
        PasswordHash, SecurityStamp, ConcurrencyStamp, FullName, Department, IsActive,
        LockoutEnd, LockoutEnabled, AccessFailedCount, CreatedUtc, LastLoginUtc
        """;

    private readonly DbSession _session;

    public DapperUserStore(DbSession session) => _session = session;

    // ---- IUserStore ----------------------------------------------------------------

    public async Task<IdentityResult> CreateAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        const string sql = $"""
            INSERT INTO dbo.Users
                (Id, UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed,
                PasswordHash, SecurityStamp, ConcurrencyStamp, FullName, Department,
                LockoutEnd, LockoutEnabled, AccessFailedCount, CreatedUtc)
            VALUES (@Id, @UserName, @NormalizedUserName, @Email, @NormalizedEmail, @EmailConfirmed,
                    @PasswordHash, @SecurityStamp, @ConcurrencyStamp, @FullName, @Department,
                    @LockoutEnd, @LockoutEnabled, @AccessFailedCount, @CreatedUtc)
            """;

        await ExecuteAsync(sql, user, cancellationToken);
        return IdentityResult.Success;
    }

    public async Task<IdentityResult> UpdateAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        /*
         * The ConcurrencyStamp predicate is Identity's own optimistic concurrency mechanism. 
         * If the row was updated by another process, the update will affect 0 rows and we return a concurrency failure.
         * The Concurrency stamp is written on every successful update.
         */
        const string sql = $"""
            UPDATE dbo.Users
            SET UserName = @UserName,
                NormalizedUserName = @NormalizedUserName,
                Email = @Email,
                NormalizedEmail = @NormalizedEmail,
                EmailConfirmed = @EmailConfirmed,
                PasswordHash = @PasswordHash,
                SecurityStamp = @SecurityStamp,
                ConcurrencyStamp = @NewConcurrencyStamp,
                FullName = @FullName,
                Department = @Department,
                IsActive = @IsActive,
                LockoutEnd = @LockoutEnd,
                LockoutEnabled = @LockoutEnabled,
                AccessFailedCount = @AccessFailedCount,
                LastLoginUtc = @LastLoginUtc
            WHERE Id = @Id AND ConcurrencyStamp = @ConcurrencyStamp
            """;

        var newStamp = Guid.NewGuid().ToString("N");

        var connection = await _session.GetConnectionAsync(cancellationToken);
        var rows = await connection.ExecuteAsync(new CommandDefinition(sql, new
        {
            user.Id,
            user.UserName,
            user.NormalizedUserName,
            user.Email,
            user.NormalizedEmail,
            user.EmailConfirmed,
            user.PasswordHash,
            user.SecurityStamp,
            user.ConcurrencyStamp,
            NewConcurrencyStamp = newStamp,
            user.FullName,
            user.Department,
            user.IsActive,
            user.LockoutEnd,
            user.LockoutEnabled,
            user.AccessFailedCount,
            user.LastLoginUtc
        }, _session.Transaction, cancellationToken: cancellationToken));

        if (rows == 0)
        {
            return IdentityResult.Failed(new IdentityError
            {
                Code = "ConcurrencyFailure",
                Description = "The user was updated by another process. Please reload and try again."
            });
        }
        user.ConcurrencyStamp = newStamp;
        return IdentityResult.Success;
    }

    public async Task<IdentityResult> DeleteAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        const string sql = "DELETE FROM dbo.Users WHERE Id = @Id";
        await ExecuteAsync(sql, new { user.Id }, cancellationToken);
        return IdentityResult.Success;
    }

    public Task<ApplicationUser?> FindByIdAsync(string userId, CancellationToken cancellationToken) =>
                Guid.TryParse(userId, out var id)
                    ? QuerySingleAsync($"SELECT {SelectColumns} FROM dbo.Users WHERE Id = @Id", new { Id = id }, cancellationToken)
                    : Task.FromResult<ApplicationUser?>(null);

    public Task<ApplicationUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken) =>
        QuerySingleAsync(
            $"SELECT {SelectColumns} FROM dbo.Users WHERE NormalizedUserName = @NormalizedUserName", new { NormalizedUserName = normalizedUserName },
            cancellationToken);

    public Task<string> GetUserIdAsync(ApplicationUser user, CancellationToken cancellationToken) =>
        Task.FromResult(user.Id.ToString());

    public Task<string?> GetUserNameAsync(ApplicationUser user, CancellationToken cancellationToken) =>
        Task.FromResult<string?>(user.UserName);

    public Task SetUserNameAsync(ApplicationUser user, string? userName, CancellationToken cancellationToken)
    {
        user.UserName = userName ?? string.Empty;
        return Task.CompletedTask;
    }

    public Task<string?> GetNormalizedUserNameAsync(ApplicationUser user, CancellationToken cancellationToken) =>
        Task.FromResult<string?>(user.NormalizedUserName);

    public Task SetNormalizedUserNameAsync(ApplicationUser user, string? normalizedName, CancellationToken cancellationToken)
    {
        user.NormalizedUserName = normalizedName ?? string.Empty;
        return Task.CompletedTask;
    }

    // ---- IUserPasswordStore --------------------------------------------------------

    public Task SetPasswordHashAsync(ApplicationUser user, string? passwordHash, CancellationToken cancellationToken)
    {
        user.PasswordHash = passwordHash;
        return Task.CompletedTask;
    }

    public Task<string?> GetPasswordHashAsync(ApplicationUser user, CancellationToken cancellationToken) =>
        Task.FromResult(user.PasswordHash);

    public Task<bool> HasPasswordAsync(ApplicationUser user, CancellationToken cancellationToken) =>
        Task.FromResult(!string.IsNullOrEmpty(user.PasswordHash));

    // ---- IUserEmailStore -----------------------------------------------------------

    public Task SetEmailAsync(ApplicationUser user, string? email, CancellationToken cancellationToken)
    {
        user.Email = email ?? string.Empty;
        return Task.CompletedTask;
    }

    public Task<string?> GetEmailAsync(ApplicationUser user, CancellationToken cancellationToken) =>
        Task.FromResult<string?>(user.Email);

    public Task<bool> GetEmailConfirmedAsync(ApplicationUser user, CancellationToken cancellationToken) =>
        Task.FromResult(user.EmailConfirmed);

    public Task SetEmailConfirmedAsync(ApplicationUser user, bool confirmed, CancellationToken cancellationToken)
    {
        user.EmailConfirmed = confirmed;
        return Task.CompletedTask;
    }

    public Task<ApplicationUser?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        QuerySingleAsync(
            $"SELECT {SelectColumns} FROM dbo.Users WHERE NormalizedEmail = @NormalizedEmail", new { NormalizedEmail = normalizedEmail },
            cancellationToken);

    public Task<string?> GetNormalizedEmailAsync(ApplicationUser user, CancellationToken cancellationToken) =>
        Task.FromResult<string?>(user.NormalizedEmail);

    public Task SetNormalizedEmailAsync(ApplicationUser user, string? normalizedEmail, CancellationToken cancellationToken)
    {
        user.NormalizedEmail = normalizedEmail ?? string.Empty;
        return Task.CompletedTask;
    }

    // ---- IUserSecurityStampStore ---------------------------------------------

    public Task SetSecurityStampAsync(ApplicationUser user, string stamp, CancellationToken cancellationToken)
    {
        user.SecurityStamp = stamp;
        return Task.CompletedTask;
    }

    public Task<string?> GetSecurityStampAsync(ApplicationUser user, CancellationToken cancellationToken) =>
        Task.FromResult<string?>(user.SecurityStamp);

    // ---- IUserRoleStore ------------------------------------------------------------

    public async Task AddToRoleAsync(ApplicationUser user, string roleName, CancellationToken cancellationToken)
    {
        /*
         * NOT EXISTS rather than a caught duplicate-key error: adding a role twice is a no-op,
         * not an exception worth surfacing.
         */
        const string sql = """
                INSERT INTO dbo.UserRoles (UserId, RoleId)
                SELECT @UserId, r.id
                FROM dbo.Roles r
                WHERE r.NormalizedName = @RoleName
                    AND NOT EXISTS (Select 1 FROM dbo.UserRoles ur WHERE ur.UserId = @UserId AND ur.RoleId = r.Id);
            """;

        await ExecuteAsync(sql, new { UserId = user.Id, RoleName = roleName.ToUpperInvariant() }, cancellationToken);
    }

    public async Task RemoveFromRoleAsync(ApplicationUser user, string roleName, CancellationToken cancellationToken)
    {
        const string sql = """
                DELETE ur
                FROM dbo.UserRoles ur
                INNER JOIN dbo.Roles r ON r.id = ur.RoleId
                WHERE ur.UserId = @UserId AND r.NormalizedName = @RoleName;
            """;

        await ExecuteAsync(sql, new { UserId = user.Id, RoleName = roleName.ToUpperInvariant() }, cancellationToken);
    }

    public async Task<IList<string>> GetRolesAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        const string sql = """
                SELECT r.Name
                FROM dbo.UserRoles ur
                INNER JOIN dbo.Roles r ON ur.RoleId = r.Id
                WHERE ur.UserId = @UserId
                ORDER BY r.Name;
            """;
        var connection = await _session.GetConnectionAsync(cancellationToken);
        var roles = await connection.QueryAsync<string>(new CommandDefinition(
            commandText: sql,
            parameters: new { UserId = user.Id },
            transaction: _session.Transaction,
            cancellationToken: cancellationToken));
        return roles.ToList();
    }

    public async Task<bool> IsInRoleAsync(ApplicationUser user, string RoleName, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT CASE WHEN EXISTS (
                Select 1 from dbo.UserRoles ur
                INNER JOIN dbo.Roles r on r.Id = ur.RoleId
                WHERE ur.UserId = @UserId AND r.NormalizedName = @RoleName
            ) THEN 1 ELSE 0 End;
            """;

        var connection = await _session.GetConnectionAsync(cancellationToken);
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            sql,
            new { UserId = user.Id, Rolename = RoleName.ToUpperInvariant() },
            _session.Transaction,
            cancellationToken: cancellationToken));
    }

    public async Task<IList<ApplicationUser>> GetUsersInRoleAsync(string roleName, CancellationToken cancellationToken)
    {
        var sql = $"""
            SELECT {SelectColumns.Replace("Id,", "u.Id,")
            .Replace("ConcurrencyStamp", "u.ConcurrencyStamp")}
            FROM dbo.Users u
            INNER JOIN dbo.UserRoles ur ON ur.UserId = u.Id
            INNER JOIN dbo.Roles r ON r.Id = ur.RoleId
            WHERE r.NormalizedName = @RoleName
            ORDER BY u.FullName;
            """;

        var connection = await _session.GetConnectionAsync(cancellationToken);
        var users = await connection.QueryAsync<ApplicationUser>(new CommandDefinition(
            sql,
            new { RoleName = roleName.ToUpperInvariant() },
            _session.Transaction,
            cancellationToken: cancellationToken));

        return users.AsList();
    }

    // ---- IUserLockoutStore ---------------------------------------------------

    public Task<DateTimeOffset?> GetLockoutEndDateAsync(ApplicationUser user, CancellationToken cancellationToken) =>
        Task.FromResult(user.LockoutEnd);

    public Task SetLockoutEndDateAsync(ApplicationUser user, DateTimeOffset? lockoutEnd, CancellationToken cancellationToken)
    {
        user.LockoutEnd = lockoutEnd;
        return Task.CompletedTask;
    }

    public Task<int> IncrementAccessFailedCountAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        /*
         * UserManager persists the change with a follow-up UpdateAsync, so this only mutates 
         * the in-memory user - matching how the EF Core store behaves. 
         */
        user.AccessFailedCount++;
        return Task.FromResult(user.AccessFailedCount);
    }

    public Task ResetAccessFailedCountAsync(ApplicationUser user, CancellationToken cancellationToken)
    {
        user.AccessFailedCount = 0;
        return Task.CompletedTask;
    }

    public Task<int> GetAccessFailedCountAsync(ApplicationUser user, CancellationToken cancellationToken) =>
        Task.FromResult(user.AccessFailedCount);

    public Task<bool> GetLockoutEnabledAsync(ApplicationUser user, CancellationToken cancellationToken) =>
        Task.FromResult(user.LockoutEnabled);

    public Task SetLockoutEnabledAsync(ApplicationUser user, bool enabled, CancellationToken cancellationToken)
    {
        user.LockoutEnabled = enabled;
        return Task.CompletedTask;
    }

    // ---- Helpers -------------------------------------------------------------------
    private async Task ExecuteAsync(string sql, object parameters, CancellationToken cancellationToken)
    {
        var connection = await _session.GetConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            commandText: sql,
            parameters: parameters,
            transaction: _session.Transaction,
            cancellationToken: cancellationToken));
    }

    private async Task<ApplicationUser?> QuerySingleAsync(string sql, object parameters, CancellationToken cancellationToken)
    {
        var connection = await _session.GetConnectionAsync(cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<ApplicationUser>(new CommandDefinition(
            commandText: sql,
            parameters: parameters,
            transaction: _session.Transaction,
            cancellationToken: cancellationToken));
    }

    public void Dispose()
    {
        //The connection is owned by the scoped session, so there is nothing to dispose here
    }
}
