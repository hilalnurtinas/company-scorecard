using CompanyScorecard.Domain.Users;
using FluentValidation;

namespace CompanyScorecard.Application.Features.Auth.Commands.Login;

public sealed class LoginCommandValidator : AbstractValidator<LoginCommand>
{
    public const int PasswordMaxLength = 128;

    public LoginCommandValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty()
            .WithMessage("E-posta zorunludur.")
            .MaximumLength(User.EmailMaxLength)
            .WithMessage("E-posta çok uzun.")
            .EmailAddress()
            .WithMessage("Geçerli bir e-posta girin.");
        RuleFor(x => x.Password)
            .NotEmpty()
            .WithMessage("Parola zorunludur.")
            .MaximumLength(PasswordMaxLength)
            .WithMessage("Parola çok uzun.");
    }
}
