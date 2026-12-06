using CompanyScorecard.Application.Common.Persistence;
using FluentValidation;

namespace CompanyScorecard.Application.Features.Customers.Queries.ListCustomers;

public sealed class ListCustomersQueryValidator : AbstractValidator<ListCustomersQuery>
{
    public const int SearchMaxLength = 200;
    public const int MaxPage = int.MaxValue / ICustomerRepository.PageSize;

    public ListCustomersQueryValidator()
    {
        RuleFor(x => x.Page)
            .InclusiveBetween(1, MaxPage)
            .WithMessage("Sayfa numarası 1 ya da daha büyük olmalı.");
        RuleFor(x => x.Search)
            .MaximumLength(SearchMaxLength)
            .WithMessage($"Arama metni en çok {SearchMaxLength} karakter olabilir.");
    }
}
