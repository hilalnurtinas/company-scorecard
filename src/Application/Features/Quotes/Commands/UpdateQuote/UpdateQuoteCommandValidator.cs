using FluentValidation;

namespace CompanyScorecard.Application.Features.Quotes.Commands.UpdateQuote;

public sealed class UpdateQuoteCommandValidator : AbstractValidator<UpdateQuoteCommand>
{
    public UpdateQuoteCommandValidator(TimeProvider timeProvider)
    {
        Include(new QuoteFieldsValidator(timeProvider));
        RuleFor(x => x.AssigneeId).NotEqual(Guid.Empty).WithMessage("Sorumlu seçin.");
    }
}
