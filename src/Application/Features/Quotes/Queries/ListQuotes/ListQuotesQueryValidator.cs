using CompanyScorecard.Application.Common.Persistence;
using FluentValidation;

namespace CompanyScorecard.Application.Features.Quotes.Queries.ListQuotes;

public sealed class ListQuotesQueryValidator : AbstractValidator<ListQuotesQuery>
{
    public const int SearchMaxLength = 200;
    public const int MaxPage = int.MaxValue / IQuoteRepository.PageSize;

    public ListQuotesQueryValidator()
    {
        RuleFor(x => x.Page)
            .InclusiveBetween(1, MaxPage)
            .WithMessage("Geçerli bir sayfa numarası girin.");
        RuleFor(x => x.Search)
            .MaximumLength(SearchMaxLength)
            .WithMessage($"Arama metni en çok {SearchMaxLength} karakter olabilir.");
        RuleFor(x => x.Status)
            .Must(status => QuoteCodes.TryParseStatusFilter(status, out _))
            .WithMessage("Geçerli bir durum seçin.");
    }
}
