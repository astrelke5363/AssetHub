using AssetHub.Domain.Entities;
using AssetHub.Infrastructure.Persistence;
using Dapper;
using Microsoft.AspNetCore.Identity;

namespace AssetHub.Infrastructure.Identity;

/*
 * Role store over Dapper. Roles are fixed reference data seeded by the migrator, so the 
 * write parths exist to satisfy "RoleManager" rather than because roles are created 
 * at runtime.
 */
internal sealed class DapperRoleStore : IRoleStore<ApplicationRole>
{
    private const string SelectColumns = "Id, Name, NormalizedName, ConcurrencyStamp, Description";

    private readonly DbSession _session;

    public DapperRoleStore(DbSession session) => _session = session;

    public async Task<IdentityResult> CreateAsync(ApplicationRole role, CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO dbo.Roles (Id, Name, NormalizedName, ConcurrencyStamp, Description)
            VALUES (@Id, @Name, @NormalizedName, @ConcurrencyStamp, @Description);
            """;

        await ExecuteAsync(sql, role, cancellationToken);
        return IdentityResult.Success;
    }

    public async Task<IdentityResult> UpdateAsync(ApplicationRole role, CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE dbo.Roles
            SET Name = @Name, NormalizedName = @NormalizedName, Description = @Description
            WHERE Id = @Id;
            """;

        await ExecuteAsync (sql, role, cancellationToken);
        return IdentityResult.Success;
    }

    public async Task<IdentityResult> DeleteAsync(ApplicationRole role, CancellationToken cancellationToken)
    {
        await ExecuteAsync("DELETE FROM dbo.Roles WHERE Id = @Id;", new {role.Id}, cancellationToken);
        return IdentityResult.Success;
    }

    public Task<string> GetRoleIdAsync(ApplicationRole role, CancellationToken cancellationToken) => Task.FromResult(role.Id.ToString());

    public Task<string?> GetRoleNameAsync(ApplicationRole role, CancellationToken cancellationToken) => Task.FromResult<string?>(role.Name);

    public Task SetRoleNameAsync(ApplicationRole role, string? roleName, CancellationToken cancellationToken)
    {
        role.Name = roleName ?? string.Empty;
        return Task.CompletedTask;
    }

    public Task<string?> GetNormalizedRoleNameAsync(ApplicationRole role, CancellationToken cancellationToken) => Task.FromResult<string?>(role.NormalizedName);

    public Task SetNormalizedRoleNameAsync(ApplicationRole role, string? normalizedName, CancellationToken cancellationToken)
    {
        role.NormalizedName = normalizedName ?? string.Empty;
        return Task.CompletedTask;
    }

    public async Task<ApplicationRole?> FindByIdAsync(string roleId, CancellationToken cancellationToken)
    {
        if(!Guid.TryParse(roleId, out var id))
        {
            return null;    
        }

        var connection = await _session.GetConnectionAsync(cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<ApplicationRole>(new CommandDefinition(
            $"SELECT {SelectColumns} FROM dbo.Roles WHERE Id = @Id;", new { Id = id }, _session.Transaction, cancellationToken: cancellationToken));
    }

    public async Task<ApplicationRole?> FindByNameAsync(string normalizedRoleName, CancellationToken cancellationToken)
    {
        var connection = await _session.GetConnectionAsync(cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<ApplicationRole>(new CommandDefinition(
            $"SELECT {SelectColumns} FROM dbo.Roles WHERE NormalizedName = @Name;",
            new { Name = normalizedRoleName },
            _session.Transaction,
            cancellationToken: cancellationToken));
    }

    private async Task ExecuteAsync(string sql, object parameters, CancellationToken cancellationToken)
    {
        var connection = await _session.GetConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(sql, parameters, _session.Transaction, cancellationToken: cancellationToken));
    }

    public void Dispose()
    {
    }

}
