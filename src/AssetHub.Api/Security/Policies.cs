using AssetHub.Domain;
using Microsoft.AspNetCore.Authorization;

namespace AssetHub.Api.Security;

//Named authroization policies
public static class Policies
{
    public const string ReadAssets = "assets:read";
    public const string WriteAssets = "assets:write";
    public const string DisposeAssets = "assets:dispose";
    public const string DeleteAssets = "assets:delete";
    public const string ManageAssignments = "assignments:manage";
    public const string ManageMaintenance = "maintenance:manage";
    public const string ManageLookups = "lookups:manage";
    public const string ReadAudit = "audit:read";
    public const string ManageUsers = "users:manage";

    public static AuthorizationBuilder AddAssetHubPolicies(this AuthorizationBuilder builder) =>
        builder
        .AddPolicy(ReadAssets, p => p.RequireAuthenticatedUser())
        .AddPolicy(WriteAssets, p => p.RequireRole(Roles.Administrator, Roles.AssetManager))
        .AddPolicy(DisposeAssets, p => p.RequireRole(Roles.Administrator, Roles.AssetManager))
        .AddPolicy(DeleteAssets, p => p.RequireRole(Roles.Administrator))
        .AddPolicy(ManageAssignments, p => p.RequireRole(Roles.Administrator, Roles.AssetManager, Roles.Technician))
        .AddPolicy(ManageMaintenance, p => p.RequireRole(Roles.Administrator, Roles.AssetManager, Roles.Technician))
        .AddPolicy(ManageLookups, p => p.RequireRole(Roles.Administrator, Roles.AssetManager))
        .AddPolicy(ReadAudit, p => p.RequireRole(Roles.Administrator, Roles.AssetManager))
        .AddPolicy(ManageUsers, p => p.RequireRole(Roles.Administrator));
}
