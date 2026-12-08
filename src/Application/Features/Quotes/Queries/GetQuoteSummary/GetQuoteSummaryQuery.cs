using System.Globalization;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Quotes.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Quotes.Queries.GetQuoteSummary;

/// <summary>
/// Açık hat özeti (dört rol; spec 0007 Req 9, plan R5): açık tekliflerin geçerli tutar toplamı, sayısı ve
/// ortalama yaşı. Yalnız müşteri süzgecine uyar; arama ve durum süzgeci yok. Hesap sunucudadır.
/// </summary>
public sealed record GetQuoteSummaryQuery(Guid? CustomerId)
    : IRequest<QuoteSummaryResponse>,
        ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

/// <summary>
/// <see cref="OpenTotal"/> değişmez kültürde tam tutar (<c>1645000.50</c>), <see cref="OpenTotalWhole"/>
/// kuruşsuz <c>AwayFromZero</c> (<c>1645001</c>); <see cref="AverageAgeDays"/> açık teklif yoksa yok.
/// </summary>
public sealed record QuoteSummaryResponse(
    string OpenTotal,
    string OpenTotalWhole,
    int OpenCount,
    int? AverageAgeDays
);

public sealed class GetQuoteSummaryQueryHandler(
    QuoteBusinessRules rules,
    IQuoteRepository quotes,
    TimeProvider timeProvider
) : IRequestHandler<GetQuoteSummaryQuery, QuoteSummaryResponse>
{
    public async Task<QuoteSummaryResponse> Handle(
        GetQuoteSummaryQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var open = await quotes.ListOpenAsync(request.CustomerId, cancellationToken);
        var total = open.Sum(q => q.Amount);
        var today = OrganizationClock.Today(timeProvider);
        return new QuoteSummaryResponse(
            total.ToString("0.00", CultureInfo.InvariantCulture),
            Math.Round(total, 0, MidpointRounding.AwayFromZero)
                .ToString("0", CultureInfo.InvariantCulture),
            open.Count,
            QuoteAge.AverageDays(open.Select(q => q.SentDate), today)
        );
    }
}
