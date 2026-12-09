using FluentValidation;

namespace CompanyScorecard.Application.Features.Quotes.Commands.CreateQuote;

public sealed class CreateQuoteCommandValidator : AbstractValidator<CreateQuoteCommand>
{
    public CreateQuoteCommandValidator(TimeProvider timeProvider)
    {
        Include(new QuoteFieldsValidator(timeProvider));
        RuleFor(x => x.AssigneeId)
            .Must(id => id != Guid.Empty)
            .When(x => x.AssigneeId is not null)
            .WithMessage("Sorumlu seçin.");
    }
}
