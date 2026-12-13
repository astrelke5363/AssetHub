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
           
