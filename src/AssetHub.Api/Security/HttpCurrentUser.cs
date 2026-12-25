using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using AssetHub.Api.Middleware;
using AssetHub.Application.Abstractions;
using AssetHub.Domain.Exceptions;

namespace AssetHub.Api.Security;

// Reads the caller out of the current request's ClaimsPrincipal
internal sealed class HttpCurrentUser : ICurrentUser
{
    //Used for audit rows written outside a request, e.g. by the startup seeder.
    private const string SystemUserName = "system";

    private readonly IHttpContextAccessor _accessor;

    public HttpCurrentUser(IHttpContextAccessor accessor) => _accessor = accessor;

    private ClaimsPrincipal? Principal => _accessor.HttpContext?.User;

    public Guid? UserId
    {
        get
        {
            /*
             * JwtSecurityTokenHandler remaps "sub" to ClaimTypes.NameIdentifier by default, so
             * check both rather than depending on whether that mapping is switched off.
             */
            var value = Principal?.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? Principal?.FindFirstValue(JwtRegisteredClaimNames.Sub);

            return Guid.TryParse(value, out var id) ? id : null;
        }
    }

    public string UserName =>
        Principal?.FindFirstValue(ClaimTypes.Name)
        ?? Principal?.FindFirstValue(JwtRegisteredClaimNames.Name)
        ?? Email
        ?? SystemUserName;

    public string? Email =>
        Principal?.FindFirstValue(ClaimTypes.Email)
        ?? Principal?.FindFirstValue(JwtRegisteredClaimNames.Email);

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated ?? false;

    public IReadOnlyList<string> Roles =>
        Principal?.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList() ?? [];

    public string? CorrelationId => _accessor.HttpContext?.Items[CorrelationIdMiddleware.ItemKey] as string;

    public bool IsInRole(string role) => Principal?.IsInRole(role) ?? false;

    public Guid RequireUserId() =>
                UserId ?? throw new InvalidCredentialsException("This operation requires a logged-in user.");
}
