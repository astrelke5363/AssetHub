using AssetHub.Application.Abstractions;
using AssetHub.Domain;
using AssetHub.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;

namespace AssetHub.UnitTests.Services;

/*
 * Shared fakes for the service tests.
 *
 * The unit of work is the one dependency that cannot simply be a no-op substitute: the
 * services put their real work inside the delegate they hand it, so a substitute that does
 * not invoke that delegate makes every test pass vacuously.
 */
internal static class ServiceTestHarness
{
    public static readonly DateTime FixedNow = new(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc);

    public static readonly Guid ActingUserId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

    public static IDateTimeProvider Clock()
    {
        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(FixedNow);
        clock.Today.Returns(DateOnly.FromDateTime(FixedNow));
        return clock;
    }

    public static ICurrentUser CurrentUser(params string[] roles)
    {
        IReadOnlyList<string> held = roles.Length == 0 ? [Roles.AssetManager] : roles;

        var user = Substitute.For<ICurrentUser>();
        user.UserId.Returns(ActingUserId);
        user.RequireUserId().Returns(ActingUserId);
        user.UserName.Returns("Test User");
        user.Email.Returns("test@assethub.local");
        user.IsAuthenticated.Returns(true);
        user.Roles.Returns(held);
        user.CorrelationId.Returns("test-correlation");

        user.IsInRole(Arg.Any<string>())
            .Returns(call => held.Contains(call.Arg<string>(), StringComparer.OrdinalIgnoreCase));

        return user;
    }

    /*
     * A unit of work that actually runs the delegate, so the repository calls inside it are
     * observable. Commit and rollback are no-ops because there is no database here.
     * NSubstitute matches generic methods per type argument, so each result type a service
     * returns from ExecuteAsync has to be set up.
     */
    public static IUnitOfWork PassThroughUnitOfWork()
    {
        var unitOfWork = Substitute.For<IUnitOfWork>();

        PassThrough<int>(unitOfWork);
        PassThrough<Contracts.Identity.AuthResponse>(unitOfWork);

        unitOfWork
            .ExecuteAsync(Arg.Any<Func<CancellationToken, Task>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Func<CancellationToken, Task>>()(call.Arg<CancellationToken>()));

        return unitOfWork;
    }

    private static void PassThrough<T>(IUnitOfWork unitOfWork) =>
        unitOfWork
            .ExecuteAsync(Arg.Any<Func<CancellationToken, Task<T>>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Func<CancellationToken, Task<T>>>()(call.Arg<CancellationToken>()));

    /*
     * UserManager is a concrete class, but every method the services call is virtual, so
     * NSubstitute can stand in for it. Only the store is required by its constructor; the
     * remaining dependencies are never reached because the virtual methods are intercepted.
     */
    public static UserManager<ApplicationUser> UserManager() =>
        Substitute.For<UserManager<ApplicationUser>>(
            Substitute.For<IUserStore<ApplicationUser>>(),
            null, null, null, null, null, null, null, null);

    public static NullLogger<T> Logger<T>() => NullLogger<T>.Instance;
}
