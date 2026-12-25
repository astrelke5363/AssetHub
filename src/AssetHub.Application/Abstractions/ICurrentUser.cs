namespace AssetHub.Application.Abstractions;

/*
 * Wraps the current user, so that application services can be tested without a real user context.
 */
public interface ICurrentUser
{
    Guid? UserId { get; }
    //Display name for audit entries. Falls back to "system" for background work.
    string UserName { get; }
    string? Email { get; }
    bool IsAuthenticated { get; }
    IReadOnlyList<string> Roles
    {
        get;
    }
    //The per-request correlation ID, for logging and tracing. Null if the request is not being traced.
    string? CorrelationId { get; }
    bool IsInRole(string role);

    //Throws when unauthenticated; use where a user id is structurally required
    Guid RequireUserId();
}
