using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Collections.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Customers;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Users;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Collections.Queries.ListRevenueLines;

/// <summary>
/// Kurumun gelir planı satırları (dört rol; spec 0012 Req 1–3): süzgeç <c>open</c> (varsayılan) ·
/// <c>overdue</c> · <c>collected</c> · <c>all</c>; arama iş no ve müşteride Türkçe karaktere duyarsız; sıra
/// dönem → iş no → oluşma sırası; 50'lik sayfa. Durum ve gecikme günü kurumun bugününe göre hesaplanır
/// (<see cref="RevenueLineState"/>); süzgeç aynı kuralı veritabanında uygular. Spec 0031 Req 8: iptal edilmiş işin
/// tahsil edilmemiş satırı yalnız <c>all</c>'da, İPTAL olarak görünür.
/// </summary>
public sealed record ListRevenueLinesQuery(string? Search, string? Status, int Page)
    : IRequest<RevenueLinePageResponse>,
        ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

public sealed record RevenueLinePageResponse(
    IReadOnlyList<RevenueLineItemResponse> Items,
    int Total,
    int OrganizationTotal,
    int Page,
    int PageSize
);

/// <summary>Liste satırı: tutar kuruşlu ve kuruşsuz (<c>AwayFromZero</c>), dönem <c>YYYY-AA</c>.</summary>
public sealed record RevenueLineItemResponse(
    Guid Id,
    string JobNumber,
    string CustomerTitle,
    string Period,
    string Amount,
    string AmountWhole,
    RevenueLineDisplayStatus Status,
    int? OverdueDays,
    DateOnly? CollectedDate
);

public sealed class ListRevenueLinesQueryValidator : AbstractValidator<ListRevenueLinesQuery>
{
    public const int SearchMaxLength = 200;
    public const int MaxPage = int.MaxValue / IRevenueLineRepository.PageSize;

    public ListRevenueLinesQueryValidator()
    {
        RuleFor(x => x.Page)
            .InclusiveBetween(1, MaxPage)
            .WithMessage("Geçerli bir sayfa numarası girin.");
        RuleFor(x => x.Search)
            .MaximumLength(SearchMaxLength)
            .WithMessage($"Arama metni en çok {SearchMaxLength} karakter olabilir.");
        RuleFor(x => x.Status)
            .Must(status => CollectionCodes.TryParseFilter(status, out _))
            .WithMessage("Geçerli bir durum seçin.");
    }
}

public sealed class ListRevenueLinesQueryHandler(
    CollectionBusinessRules rules,
    IRevenueLineRepository lines,
    TimeProvider timeProvider
) : IRequestHandler<ListRevenueLinesQuery, RevenueLinePageResponse>
{
    public async Task<RevenueLinePageResponse> Handle(
        ListRevenueLinesQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var search = CustomerText.Fold(request.Search);

        // Doğrulayıcı tanımsız kodu reddetmiştir.
        _ = CollectionCodes.TryParseFilter(request.Status, out var filter);
        var today = OrganizationClock.Today(timeProvider);
        var result = await lines.ListAsync(
            filter,
            search.Length == 0 ? null : search,
            request.Page,
            Period.FromDate(today),
            cancellationToken
        );
        return new RevenueLinePageResponse(
            [
                .. result.Items.Select(view =>
                {
                    var state = RevenueLineState.Of(
                        view.Status,
                        view.Period,
                        today,
                        view.JobStatus
                    );
                    return new RevenueLineItemResponse(
                        view.Id,
                        view.JobNumber,
                        view.CustomerTitle,
                        view.Period.ToString(),
                        CollectionCodes.Amount(view.Amount),
                        CollectionCodes.Whole(view.Amount),
                        state.Status,
                        state.OverdueDays,
                        view.CollectedDate
                    );
                }),
            ],
            result.Total,
            result.OrganizationTotal,
            request.Page,
            IRevenueLineRepository.PageSize
        );
    }
}
