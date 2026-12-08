using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Quotes.Rules;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Quotes.Queries.GetQuoteRevisions;

/// <summary>
/// Teklifin sürümleri, R0'dan başlayarak (dört rol; spec 0008 Req 11, 13): tutar, gönderim tarihi, durum.
/// Başka kurumun teklifi "bulunamadı"dır (Req 14).
/// </summary>
public sealed record GetQuoteRevisionsQuery(Guid Id)
    : IRequest<IReadOnlyList<QuoteRevisionResponse>>,
        ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

public sealed class GetQuoteRevisionsQueryHandler(QuoteBusinessRules rules, IQuoteRepository quotes)
    : IRequestHandler<GetQuoteRevisionsQuery, IReadOnlyList<QuoteRevisionResponse>>
{
    public async Task<IReadOnlyList<QuoteRevisionResponse>> Handle(
        GetQuoteRevisionsQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var view = rules.EnsureFound(
            await quotes.ListRevisionsAsync(request.Id, cancellationToken)
        );
        return [.. view.Revisions.Select(r => QuoteRevisionResponse.From(view.Status, r))];
    }
}

/// <summary>Tek sürüm (dört rol; spec 0008 Req 11): yoksa ya da teklif başka kurumunsa "bulunamadı".</summary>
public sealed record GetQuoteRevisionQuery(Guid Id, int RevisionNo)
    : IRequest<QuoteRevisionResponse>,
        ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

public sealed class GetQuoteRevisionQueryHandler(QuoteBusinessRules rules, IQuoteRepository quotes)
    : IRequestHandler<GetQuoteRevisionQuery, QuoteRevisionResponse>
{
    public async Task<QuoteRevisionResponse> Handle(
        GetQuoteRevisionQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var view = rules.EnsureFound(
            await quotes.ListRevisionsAsync(request.Id, cancellationToken)
        );
        var revision = rules.EnsureFound(
            view.Revisions.SingleOrDefault(r => r.RevisionNo == request.RevisionNo)
        );
        return QuoteRevisionResponse.From(view.Status, revision);
    }
}

/// <summary>
/// Sürümün salt okunur görünümü: tutar değişmez kültürde tam ve kuruşsuz; durum gönderildi · taslak ·
/// gönderilmedi (<see cref="QuoteRevisionStates"/>).
/// </summary>
public sealed record QuoteRevisionResponse(
    string Revision,
    string Subject,
    string Amount,
    string AmountWhole,
    DateOnly? ValidUntil,
    string? Note,
    DateOnly? SentDate,
    QuoteRevisionState State
)
{
    public static QuoteRevisionResponse From(QuoteStatus quoteStatus, QuoteRevisionView revision)
    {
        var amount = new QuoteAmount(revision.Amount);
        return new QuoteRevisionResponse(
            QuoteRevision.LabelOf(revision.RevisionNo),
            revision.Subject,
            amount.ToInvariantString(),
            amount.WholeToInvariantString(),
            revision.ValidUntil,
            revision.Note,
            revision.SentDate,
            QuoteRevisionStates.Of(quoteStatus, revision.SentDate)
        );
    }
}
