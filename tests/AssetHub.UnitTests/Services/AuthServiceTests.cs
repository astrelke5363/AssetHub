using AssetHub.Application.Abstractions;
using AssetHub.Application.Services;
using AssetHub.Contracts.Identity;
using AssetHub.Domain;
using AssetHub.Domain.Entities;
using AssetHub.Domain.Enums;
using AssetHub.Domain.Exceptions;
using Microsoft.AspNetCore.Identity;
using static AssetHub.UnitTests.Services.ServiceTestHarness;

namespace AssetHub.UnitTests.Services;

/*
 * Sign-in, refresh and sign-out (AUTH-01, AUTH-02, AUTH-03). The failure paths matter most:
 * every one of them must refuse with the same exception type, and the security-relevant side
 * effects (lockout counting, reuse detection) must happen even though the call throws.
 */
public class AuthServiceTests
{
    private const string WrongCredentials = "Email or password is incorrect.";
    private const string ClientIp = "203.0.113.7";

    private static readonly TimeSpan RefreshLifetime = TimeSpan.FromDays(7);

    private readonly UserManager<ApplicationUser> _userManager = UserManager();
    private readonly ITokenService _tokens = Substitute.For<ITokenService>();
    private readonly IRefreshTokenRepository _refreshTokens = Substitute.For<IRefreshTokenRepository>();
    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly IAuditWriter _audit = Substitute.For<IAuditWriter>();
    private readonly IUnitOfWork _unitOfWork = PassThroughUnitOfWork();
    private readonly AuthService _service;

    private readonly ApplicationUser _user = new()
    {
        Id = Guid.Parse("11111111-2222-3333-4444-555555555555"),
        UserName = "user@assethub.local",
        Email = "user@assethub.local",
        FullName = "Test User",
        Department = "IT",
        IsActive = true
    };

    public AuthServiceTests()
    {
        _tokens.CreateAccessToken(Arg.Any<ApplicationUser>(), Arg.Any<IReadOnlyList<string>>())
            .Returns(new AccessToken("access-token", FixedNow.AddMinutes(15)));
        _tokens.CreateRefreshToken().Returns("new-refresh-token");
        _tokens.HashRefreshToken(Arg.Any<string>()).Returns(call => "hash:" + call.Arg<string>());
        _tokens.RefreshTokenLifetime.Returns(RefreshLifetime);

        _userManager.GetRolesAsync(Arg.Any<ApplicationUser>())
            .Returns(new List<string> { Roles.Administrator });

        _service = new AuthService(
            _userManager, _tokens, _refreshTokens, _users, _audit, _unitOfWork,
            CurrentUser(), Clock(), Logger<AuthService>());
    }

    private static LoginRequest Login(string password = "correct-password") => new()
    {
        Email = "user@assethub.local",
        Password = password
    };

    private void UserExistsWithPassword(string password = "correct-password")
    {
        _userManager.FindByNameAsync(_user.Email).Returns(_user);
        _userManager.CheckPasswordAsync(_user, password).Returns(true);
    }

    // ---- Sign-in (AUTH-01) ------------------------------------------------------------

    [Fact]
    public async Task Valid_credentials_return_a_token_pair_and_the_user_with_their_roles()
    {
        UserExistsWithPassword();

        var response = await _service.LoginAsync(Login(), ClientIp);

        response.AccessToken.Should().Be("access-token");
        response.RefreshToken.Should().Be("new-refresh-token");
        response.ExpiresUtc.Should().Be(FixedNow.AddMinutes(15));
        response.User.Id.Should().Be(_user.Id);
        response.User.Email.Should().Be(_user.Email);
        response.User.Roles.Should().ContainSingle().Which.Should().Be(Roles.Administrator);
    }

    [Fact]
    public async Task A_successful_sign_in_records_the_login_and_writes_an_audit_entry_in_one_transaction()
    {
        UserExistsWithPassword();

        await _service.LoginAsync(Login(), ClientIp);

        await _unitOfWork.Received(1).ExecuteAsync(
            Arg.Any<Func<CancellationToken, Task<AuthResponse>>>(), Arg.Any<CancellationToken>());
        await _users.Received(1).RecordLoginAsync(_user.Id, FixedNow, Arg.Any<CancellationToken>());
        await _audit.Received(1).WriteAsync(
            "User", _user.Id.ToString(), AuditAction.LoggedIn,
            Arg.Any<string>(), Arg.Any<object?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Only_the_hash_of_the_refresh_token_is_stored()
    {
        UserExistsWithPassword();

        await _service.LoginAsync(Login(), ClientIp);

        await _refreshTokens.Received(1).InsertAsync(
            Arg.Is<RefreshToken>(t =>
                t.UserId == _user.Id &&
                t.TokenHash == "hash:new-refresh-token" &&
                t.CreatedUtc == FixedNow &&
                t.ExpiresUtc == FixedNow.Add(RefreshLifetime) &&
                t.CreatedByIp == ClientIp),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_successful_sign_in_resets_the_failure_count()
    {
        UserExistsWithPassword();

        await _service.LoginAsync(Login(), ClientIp);

        await _userManager.Received(1).ResetAccessFailedCountAsync(_user);
    }

    [Fact]
    public async Task An_unknown_email_is_refused_with_the_generic_message()
    {
        _userManager.FindByNameAsync(Arg.Any<string>()).Returns((ApplicationUser?)null);

        var act = () => _service.LoginAsync(Login(), ClientIp);

        var thrown = await act.Should().ThrowAsync<InvalidCredentialsException>().WithMessage(WrongCredentials);
        thrown.Which.ErrorCode.Should().Be("unauthenticated");
        await _refreshTokens.DidNotReceiveWithAnyArgs().InsertAsync(default!, default);
    }

    [Fact]
    public async Task A_wrong_password_is_refused_with_the_same_message_and_counts_toward_lockout()
    {
        UserExistsWithPassword();

        var act = () => _service.LoginAsync(Login("wrong-password"), ClientIp);

        await act.Should().ThrowAsync<InvalidCredentialsException>().WithMessage(WrongCredentials);
        await _userManager.Received(1).AccessFailedAsync(_user);
        await _userManager.DidNotReceive().ResetAccessFailedCountAsync(Arg.Any<ApplicationUser>());
        await _refreshTokens.DidNotReceiveWithAnyArgs().InsertAsync(default!, default);
    }

    [Fact]
    public async Task A_deactivated_account_is_refused_with_the_same_message_without_checking_the_password()
    {
        _user.IsActive = false;
        UserExistsWithPassword();

        var act = () => _service.LoginAsync(Login(), ClientIp);

        await act.Should().ThrowAsync<InvalidCredentialsException>().WithMessage(WrongCredentials);
        await _userManager.DidNotReceive().CheckPasswordAsync(Arg.Any<ApplicationUser>(), Arg.Any<string>());
    }

    [Fact]
    public async Task A_locked_account_is_refused_even_with_the_correct_password()
    {
        UserExistsWithPassword();
        _userManager.IsLockedOutAsync(_user).Returns(true);

        var act = () => _service.LoginAsync(Login(), ClientIp);

        var thrown = await act.Should().ThrowAsync<InvalidCredentialsException>()
            .WithMessage("This account is temporarily locked. Try again later.");
        thrown.Which.ErrorCode.Should().Be("unauthenticated");
        await _userManager.DidNotReceive().CheckPasswordAsync(Arg.Any<ApplicationUser>(), Arg.Any<string>());
        await _refreshTokens.DidNotReceiveWithAnyArgs().InsertAsync(default!, default);
    }

    // ---- Refresh (AUTH-02) ------------------------------------------------------------

    private RefreshToken StoredToken(DateTime? revokedUtc = null, DateTime? expiresUtc = null) => new()
    {
        Id = 42,
        UserId = _user.Id,
        TokenHash = "hash:old-refresh-token",
        CreatedUtc = FixedNow.AddDays(-1),
        ExpiresUtc = expiresUtc ?? FixedNow.AddDays(6),
        RevokedUtc = revokedUtc
    };

    private static RefreshRequest Refresh(string token = "old-refresh-token") => new() { RefreshToken = token };

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_missing_refresh_token_is_refused(string token)
    {
        var act = () => _service.RefreshAsync(Refresh(token), ClientIp);

        await act.Should().ThrowAsync<InvalidCredentialsException>().WithMessage("A refresh token is required.");
        await _refreshTokens.DidNotReceiveWithAnyArgs().GetByHashAsync(default!, default);
    }

    [Fact]
    public async Task An_unknown_refresh_token_is_refused()
    {
        _refreshTokens.GetByHashAsync("hash:old-refresh-token", Arg.Any<CancellationToken>())
            .Returns((RefreshToken?)null);

        var act = () => _service.RefreshAsync(Refresh(), ClientIp);

        await act.Should().ThrowAsync<InvalidCredentialsException>().WithMessage("Invalid refresh token.");
    }

    [Fact]
    public async Task A_valid_refresh_token_is_exchanged_for_a_new_pair_and_revoked_with_its_successor_recorded()
    {
        _refreshTokens.GetByHashAsync("hash:old-refresh-token", Arg.Any<CancellationToken>())
            .Returns(StoredToken());
        _userManager.FindByIdAsync(_user.Id.ToString()).Returns(_user);

        var response = await _service.RefreshAsync(Refresh(), ClientIp);

        response.RefreshToken.Should().Be("new-refresh-token").And.NotBe("old-refresh-token");
        await _refreshTokens.Received(1).RevokeAsync(42, FixedNow, "hash:new-refresh-token", Arg.Any<CancellationToken>());
        await _refreshTokens.Received(1).InsertAsync(
            Arg.Is<RefreshToken>(t => t.TokenHash == "hash:new-refresh-token"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Reusing_a_rotated_refresh_token_revokes_every_session_the_user_has()
    {
        // A token that has already been revoked is being presented again: treated as theft.
        _refreshTokens.GetByHashAsync("hash:old-refresh-token", Arg.Any<CancellationToken>())
            .Returns(StoredToken(revokedUtc: FixedNow.AddMinutes(-5)));

        var act = () => _service.RefreshAsync(Refresh(), ClientIp);

        await act.Should().ThrowAsync<InvalidCredentialsException>();
        await _refreshTokens.Received(1).RevokeAllForUserAsync(_user.Id, FixedNow, Arg.Any<CancellationToken>());
        await _refreshTokens.DidNotReceiveWithAnyArgs().InsertAsync(default!, default);
    }

    [Fact]
    public async Task An_expired_refresh_token_is_refused_without_revoking_other_sessions()
    {
        _refreshTokens.GetByHashAsync("hash:old-refresh-token", Arg.Any<CancellationToken>())
            .Returns(StoredToken(expiresUtc: FixedNow.AddSeconds(-1)));

        var act = () => _service.RefreshAsync(Refresh(), ClientIp);

        await act.Should().ThrowAsync<InvalidCredentialsException>().WithMessage("That refresh token has expired");
        await _refreshTokens.DidNotReceiveWithAnyArgs().RevokeAllForUserAsync(default, default, default);
    }

    [Fact]
    public async Task A_refresh_token_belonging_to_a_deactivated_user_is_refused()
    {
        _user.IsActive = false;
        _refreshTokens.GetByHashAsync("hash:old-refresh-token", Arg.Any<CancellationToken>())
            .Returns(StoredToken());
        _userManager.FindByIdAsync(_user.Id.ToString()).Returns(_user);

        var act = () => _service.RefreshAsync(Refresh(), ClientIp);

        await act.Should().ThrowAsync<InvalidCredentialsException>();
        await _refreshTokens.DidNotReceiveWithAnyArgs().InsertAsync(default!, default);
    }

    // ---- Sign-out (AUTH-03) -----------------------------------------------------------

    [Fact]
    public async Task Signing_out_revokes_the_presented_refresh_token()
    {
        _refreshTokens.GetByHashAsync("hash:old-refresh-token", Arg.Any<CancellationToken>())
            .Returns(StoredToken());

        await _service.LogoutAsync(Refresh());

        await _refreshTokens.Received(1).RevokeAsync(42, FixedNow, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Signing_out_with_an_unknown_token_succeeds_silently()
    {
        _refreshTokens.GetByHashAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((RefreshToken?)null);

        var act = () => _service.LogoutAsync(Refresh("not-a-real-token"));

        await act.Should().NotThrowAsync();
        await _refreshTokens.DidNotReceiveWithAnyArgs().RevokeAsync(default, default, default, default);
    }

    [Fact]
    public async Task Signing_out_without_a_token_succeeds_silently_and_touches_nothing()
    {
        await _service.LogoutAsync(Refresh(string.Empty));

        await _refreshTokens.DidNotReceiveWithAnyArgs().GetByHashAsync(default!, default);
    }
}
