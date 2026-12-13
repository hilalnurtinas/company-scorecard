using System.Globalization;
using CompanyScorecard.Application.Common.Documents;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Quotes.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Quotes;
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

/// <summary>Belge baytları ve dosya adı: <c>TKF-2026-014-R1.pdf</c>, taslakta <c>…-R1-TASLAK.pdf</c> (Req 8).</summary>
public sealed record QuoteRevisionPdf(byte[] Content, string FileName);

public sealed class GetQuoteRevisionPdfQueryHandler(
    QuoteBusinessRules rules,
    IQuoteRepository quotes,
    IOrganizationRepository organizations,
    IQuoteDocumentRenderer renderer,
    TimeProvider timeProvider
) : IRequestHandler<GetQuoteRevisionPdfQuery, QuoteRevisionPdf>
{
    /// <summary>v1 tek para birimi (BR-15; plan 0027 R4): kurum ayarı gelince oradan okunur.</summary>
    public const string CurrencySymbol = "₺";

    private const string DateFormat = "dd.MM.yyyy";
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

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

        // Gönderilmemiş her sürüm taslaktır: TASLAK'ın R0'ı, REVİZYONDA'nın açık revizyonu, kapalı teklifin hiç
        // gönderilmemiş sürümü (Req 3; plan 0027 R2).
        var isDraft = revision.SentDate is null;
        var label = QuoteRevision.LabelOf(revision.RevisionNo);
        var document = new QuoteDocument(
            organization.Name,
            quote.Number,
            label,
            Date(revision.QuoteDate),
            revision.ValidUntil is { } validUntil ? Date(validUntil) : null,
            quote.CustomerTitle,
            revision.Subject,
            Amount(revision.Amount),
            string.IsNullOrWhiteSpace(revision.Note) ? null : revision.Note,
            Date(OrganizationClock.Today(timeProvider)),
            isDraft
        );
        var fileName = $"{quote.Number}-{label}{(isDraft ? "-TASLAK" : "")}.pdf";
        return new QuoteRevisionPdf(renderer.Render(document), fileName);
    }

    private static string Date(DateOnly date) =>
        date.ToString(DateFormat, CultureInfo.InvariantCulture);

    /// <summary>Sembollü, kuruşlu tam tutar (Req 5): <c>₺1.250.000,50</c>. Hesap yok, yalnız biçim.</summary>
    public static string Amount(decimal amount) => CurrencySymbol + amount.ToString("N2", Turkish);
}
