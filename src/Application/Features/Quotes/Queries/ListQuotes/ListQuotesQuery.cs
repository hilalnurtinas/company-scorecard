using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Quotes.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Customers;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Quotes.Queries.ListQuotes;

/// <summary>
/// Kurumun teklifleri (dört rol, Req 7, 9): son değişiklik sırası (eşitlikte numara azalan), 50'lik
/// sayfa; arama teklif no, müşteri ve konuda büyük/küçük harfe ve Türkçe karaktere duyarsız; isteğe
/// bağlı müşteri süzgeci. Durum süzgeci (spec 0007, Req 10): <c>all</c> (varsayılan) · <c>open</c> ·
/// tek durum; açık tekliflerde yaş.
/// </summary>
public sealed record ListQuotesQuery(string? Search, Guid? CustomerId, string? Status, int Page)
    : IRequest<QuotePageResponse>,
        ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

public sealed record QuotePageResponse(
    IReadOnlyList<QuoteResponse> Items,
    int Total,
    int Page,
    int PageSize
);

public sealed class ListQuotesQueryHandler(
    QuoteBusinessRules rules,
    IQuoteRepository quotes,
    TimeProvider timeProvider
) : IRequestHandler<ListQuotesQuery, QuotePageResponse>
{
    public async Task<QuotePageResponse> Handle(
        ListQuotesQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var search = CustomerText.Fold(request.Search);

        // Doğrulayıcı tanımsız kodu reddetmiştir.
        _ = QuoteCodes.TryParseStatusFilter(request.Status, out var statuses);
        var result = await quotes.ListAsync(
            search.Length == 0 ? null : search,
            request.CustomerId,
            statuses,
            request.Page,
            cancellationToken
        );
        var today = OrganizationClock.Today(timeProvider);
        return new QuotePageResponse(
            [.. result.Items.Select(view => QuoteResponse.From(view, today))],
            result.Total,
            request.Page,
            IQuoteRepository.PageSize
        );
    }
}
