using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Quotes.Rules;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Quotes.Queries.GetQuoteCustomerDecisions;

/// <summary>
/// Panelin "Müşteri kararı" bölümü (spec 0030 Req 6, 8; dört rol; plan A-4). Başka kurumun teklifi "bulunamadı"dır
/// (Req 9). Karar verilmiş her sürüm; teklif GÖNDERİLDİ, geçerli sürüme bağlı etkin bir bağlantı var ve o sürüme karar
/// yoksa "bekleniyor" sürümü.
/// </summary>
public sealed record GetQuoteCustomerDecisionsQuery(Guid Id)
    : IRequest<QuoteCustomerDecisionsResponse>,
        ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

/// <summary>Kararlar (sürüm sırasıyla) ve bekleyen sürümün etiketi (yoksa null).</summary>
public sealed record QuoteCustomerDecisionsResponse(
    IReadOnlyList<CustomerDecisionResponse> Decisions,
    string? WaitingRevision
);

/// <summary>Tür, sürüm etiketi, ad soyad, gerekçe (yalnız red, varsa) ve zaman.</summary>
public sealed record CustomerDecisionResponse(
    CustomerDecisionKind Kind,
    string Revision,
    string Name,
    string? Reason,
    DateTimeOffset DecidedAt
);

public sealed class GetQuoteCustomerDecisionsQueryHandler(
    QuoteBusinessRules rules,
    IQuoteRepository quotes,
    IQuoteShareLinkRepository links,
    TimeProvider timeProvider
) : IRequestHandler<GetQuoteCustomerDecisionsQuery, QuoteCustomerDecisionsResponse>
{
    public async Task<QuoteCustomerDecisionsResponse> Handle(
        GetQuoteCustomerDecisionsQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var quote = rules.EnsureFound(await quotes.GetViewAsync(request.Id, cancellationToken));
        var decisions = await quotes.ListDecisionsAsync(quote.Id, cancellationToken);
        string? waiting = null;
        if (
            quote.Status == QuoteStatus.Sent
            && decisions.All(d => d.RevisionNo != quote.RevisionNo)
        )
        {
            var link = await links.FindActiveAsync(
                quote.Id,
                timeProvider.GetUtcNow(),
                cancellationToken
            );
            if (link?.RevisionNo == quote.RevisionNo)
            {
                waiting = QuoteRevision.LabelOf(quote.RevisionNo);
            }
        }

        return new QuoteCustomerDecisionsResponse(
            [
                .. decisions.Select(d => new CustomerDecisionResponse(
                    d.Kind,
                    QuoteRevision.LabelOf(d.RevisionNo),
                    d.Name,
                    d.Reason,
                    d.DecidedAt
                )),
            ],
            waiting
        );
    }
}
