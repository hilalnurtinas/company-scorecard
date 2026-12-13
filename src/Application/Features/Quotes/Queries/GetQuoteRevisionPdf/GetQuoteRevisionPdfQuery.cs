using CompanyScorecard.Application.Common.Documents;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Quotes.Documents;
using CompanyScorecard.Application.Features.Quotes.Rules;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Quotes.Queries.GetQuoteRevisionPdf;

/// <summary>
/// Teklif sürümünün PDF'i (spec 0027; dört rol, Req 9). Teklif başka kurumunsa ya da sürüm yoksa "bulunamadı"
/// (Req 10). Değerler sürümün kayıtlı değerleridir (BR-3); kurum adı ve müşteri unvanı üretim anındakidir (Req 4).
/// Belge saklanmaz, EventLog'a ve loga yazılmaz (Req 11). Hiçbir şey değiştirmez.
/// </summary>
public sealed record GetQuoteRevisionPdfQuery(Guid Id, int RevisionNo)
    : IRequest<QuoteRevisionPdf>,
        ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

public sealed class GetQuoteRevisionPdfQueryHandler(
    QuoteBusinessRules rules,
    IQuoteRepository quotes,
    IOrganizationRepository organizations,
    IQuoteDocumentRenderer renderer,
    TimeProvider timeProvider
) : IRequestHandler<GetQuoteRevisionPdfQuery, QuoteRevisionPdf>
{
    public async Task<QuoteRevisionPdf> Handle(
        GetQuoteRevisionPdfQuery request,
        CancellationToken cancellationToken
    )
    {
        var session = rules.EnsureSession();
        var quote = rules.EnsureFound(await quotes.GetViewAsync(request.Id, cancellationToken));
        var revisions = rules.EnsureFound(
            await quotes.ListRevisionsAsync(request.Id, cancellationToken)
        );
        var revision = rules.EnsureFound(
            revisions.Revisions.SingleOrDefault(r => r.RevisionNo == request.RevisionNo)
        );
        var organization = rules.EnsureFound(
            await organizations.GetAsync(session.OrganizationId, cancellationToken)
        );

        return QuoteDocumentFactory.Render(
            renderer,
            organization.Name,
            quote,
            revision,
            timeProvider
        );
    }
}
