using FluentValidation;

namespace CompanyScorecard.Application.Features.Quotes.Commands.WinQuote;

public sealed class WinQuoteCommandValidator : AbstractValidator<WinQuoteCommand>
{
    public WinQuoteCommandValidator() => Include(new WinFieldsValidator());
}
