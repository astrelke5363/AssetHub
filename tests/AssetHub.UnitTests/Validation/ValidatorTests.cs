using AssetHub.Application.Validation;
using AssetHub.Contracts.Identity;
using FluentValidation.TestHelper;

namespace AssetHub.UnitTests.Validation;

/*
 * The validators are the API's first gate, so the cases that matter are the ones that must be
 * rejected. A validator that accepts everything passes a happy-path test too.
 */
public class IdentityValidatorTests
{
    private readonly LoginRequestValidator _validator = new();

    private static LoginRequest AValidRequest() => new()
    {
        Email = "user@assethub.local",
        Password = "abc"
    };

    [Fact]
    public void A_well_formed_login_passes()
    {
        _validator.TestValidate(AValidRequest()).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Login_does_not_apply_the_password_policy()
    {
        // Deliberate: rejecting a weak password at sign-in tells an attacker their guess was
        // too short to be a real password.
        var result = _validator.TestValidate(AValidRequest() with { Password = "abc" });

        result.ShouldNotHaveValidationErrorFor(x => x.Password);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void An_email_is_required(string email)
    {
        var result = _validator.TestValidate(AValidRequest() with { Email = email });

        result.ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorMessage("Enter your email address.");
    }

    [Fact]
    public void A_malformed_email_is_rejected()
    {
        var result = _validator.TestValidate(AValidRequest() with { Email = "not-an-email" });

        result.ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorMessage("That does not look like an email address.");
    }

    [Fact]
    public void An_email_longer_than_200_characters_is_rejected()
    {
        var email = new string('a', 190) + "@assethub.local"; // 205 characters

        _validator.TestValidate(AValidRequest() with { Email = email })
            .ShouldHaveValidationErrorFor(x => x.Email);
    }

    [Fact]
    public void A_password_is_required()
    {
        var result = _validator.TestValidate(AValidRequest() with { Password = string.Empty });

        result.ShouldHaveValidationErrorFor(x => x.Password)
            .WithErrorMessage("Enter your password.");
    }
}
