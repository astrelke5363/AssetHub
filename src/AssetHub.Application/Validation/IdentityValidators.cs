using AssetHub.Contracts.Identity;
using FluentValidation;

namespace AssetHub.Application.Validation;
public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("Enter your email address.")
            .EmailAddress().WithMessage("That does not look like an email address.")
            .MaximumLength(200);

        /*
         * No complexity rules on login - only on the requests that set a password. Rejecting a 
         * weak password at sign-in would tell an attacker their guess was too short to be real
         */
        RuleFor(x => x.Password)
            .NotEmpty().WithMessage("Enter your password.");
    }
}

public sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty();

        RuleFor(x => x.NewPassword)
            .SetValidator(new PasswordValidator())
            .NotEqual(x => x.CurrentPassword)
            .WithMessage("The new password must be different from the current one.");
    }
}

/*
 * Mirrors the Identity password policy configured in the API. Duplicated deliberately so
 * the user gets a field-level message before the round-trip, rather than a generic error 
 * from the API after it -- The API's policy remains the authority.
 */
internal sealed class PasswordValidator : AbstractValidator<string>
{
    public PasswordValidator()
    {
        RuleFor(password => password)
            .NotEmpty().WithMessage("A password is required.")
            .MinimumLength(12).WithMessage("Use at least 12 characters.")
            .MaximumLength(128)
            .Matches("[A-Z]").WithMessage("Include at least one uppercase letter.")
            .Matches("[a-z]").WithMessage("Include at least one lowercase letter.")
            .Matches("[0-9]").WithMessage("Include at least one digit.")
            .Matches("[^a-zA-Z0-9]").WithMessage("Include at least one symbol.");
    }
}


