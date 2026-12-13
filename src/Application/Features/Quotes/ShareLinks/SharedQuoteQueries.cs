using CompanyScorecard.Application.Common.Documents;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Quotes.Documents;
using CompanyScorecard.Domain.Quotes;
using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Quotes.ShareLinks;

/// <summary>Müşteri sayfasının durumu (spec 0029 Req 4, 6).</summary>
public enum SharedQuoteState
{
    /// <summary>Bağlı sürüm hâlâ teklifin geçerli gönderilmiş sürümü: içerik görünür.</summary>
    Open = 1,

    /// <summary>Teklif revizyona girdi ya da yeni sürüm gönderildi: içerik görünmez.</summary>
    Updated = 2,

    /// <summary>Teklif KAZANILDI, KAYBEDİLDİ ya da VAZGEÇİLDİ: içerik görünmez.</summary>
    Closed = 3,
}

/// <summary>
/// Oturumsuz müşteri sayfası (spec 0029 Req 4–7, ADR-0010). Oturum yoktur (<c>ISecuredRequest</c> değil); kurum yalnız
/// bağlantı özetinden bulunur, içerik kurumun filtreli bağlamıyla okunur. Hiçbir şey yazmaz (açılış kaydı yok, Req 8).
/// Bağlantı yok, süresi dolmuş, geri alınmış ya da yenilenmiş: tek "bulunamadı" (hangisi olduğu söylenmez, Req 5).
/// </summary>
public sealed record GetSharedQuoteQuery(string? Token) : IRequest<SharedQuoteResponse>;

/// <summary>
/// Durum ve kurum adı her zaman; teklif alanları yalnız <see cref="SharedQuoteState.Open"/>'da (Req 6: güncellendi ve
/// kapalı durumunda numara, tutar ve durum görünmez). Tutar değişmez kültürde tam tutar; önyüz biçimlendirir.
/// </summary>
public sealed record SharedQuoteResponse(
    SharedQuoteState State,
    string OrganizationName,
    SharedQuoteContent? Content
);

/// <summary>Bağlı sürümün müşteriye gösterilen alanları (Req 4): iletişim, sorumlu, durum yok.</summary>
public sealed record SharedQuoteContent(
    string Number,
    string Revision,
    DateOnly QuoteDate,
    DateOnly? ValidUntil,
    string CustomerTitle,
    string Subject,
    string Amount,
    string? Note
);

/// <summary>Bağlı sürümün PDF'i (Req 4): yalnız <see cref="SharedQuoteState.Open"/>; diğer her durumda "bulunamadı".</summary>
public sealed record GetSharedQuotePdfQuery(string? Token) : IRequest<QuoteRevisionPdf>;

/// <summary>Bağlantıdan teklife: geçerli bağlantıyı, kurumu, teklifi ve bağlı sürümü çözer (iki sorgunun ortak yolu).</summary>
public sealed class SharedQuoteResolver(
    IQuoteShareLinkLookup lookup,
    ISharedQuoteReader reader,
    TimeProvider timeProvider
)
{
    /// <summary>Bağlantı değerinin üst sınırı: 43 karakterlik base64url; daha uzunu aranmaz.</summary>
    public const int TokenMaxLength = 128;

    public async Task<(
        SharedQuoteState State,
        SharedQuoteData Data,
        QuoteRevisionView? Revision
    )> ResolveAsync(string? token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > TokenMaxLength)
        {
            throw NotFound();
        }

        var now = timeProvider.GetUtcNow();
        var credential = await lookup.FindByTokenHashAsync(
            QuoteShareLink.Hash(token),
            cancellationToken
        );
        if (credential is null || credential.RevokedAt is not null || now >= credential.ExpiresAt)
        {
            throw NotFound();
        }

        var data = await reader.ReadAsync(
            credential.OrganizationId,
            credential.QuoteId,
            cancellationToken
        ) ?? throw NotFound();
        var quote = data.Quote;
        if (quote.Status is QuoteStatus.Won or QuoteStatus.Lost or QuoteStatus.Abandoned)
        {
            return (SharedQuoteState.Closed, data, null);
        }

        if (quote.Status != QuoteStatus.Sent || quote.RevisionNo != credential.RevisionNo)
        {
            return (SharedQuoteState.Updated, data, null);
        }

        var revision = data.Revisions.Revisions.SingleOrDefault(r =>
            r.RevisionNo == credential.RevisionNo
        ) ?? throw NotFound();
        return (SharedQuoteState.Open, data, revision);
    }

    /// <summary>Her geçersiz bağlantı için aynı yanıt (Req 5).</summary>
    public static NotFoundException NotFound() => new("Kayıt bulunamadı.");
}

public sealed class GetSharedQuoteQueryHandler(SharedQuoteResolver resolver)
    : IRequestHandler<GetSharedQuoteQuery, SharedQuoteResponse>
{
    public async Task<SharedQuoteResponse> Handle(
        GetSharedQuoteQuery request,
        CancellationToken cancellationToken
    )
    {
        var (state, data, revision) = await resolver.ResolveAsync(request.Token, cancellationToken);
        if (revision is null)
        {
            return new SharedQuoteResponse(state, data.OrganizationName, null);
        }

        var quote = data.Quote;
        return new SharedQuoteResponse(
            state,
            data.OrganizationName,
            new SharedQuoteContent(
                quote.Number,
                QuoteRevision.LabelOf(revision.RevisionNo),
                revision.QuoteDate,
                revision.ValidUntil,
                quote.CustomerTitle,
                revision.Subject,
                new QuoteAmount(revision.Amount).ToInvariantString(),
                string.IsNullOrWhiteSpace(revision.Note) ? null : revision.Note
            )
        );
    }
}

public sealed class GetSharedQuotePdfQueryHandler(
    SharedQuoteResolver resolver,
    IQuoteDocumentRenderer renderer,
    TimeProvider timeProvider
) : IRequestHandler<GetSharedQuotePdfQuery, QuoteRevisionPdf>
{
    public async Task<QuoteRevisionPdf> Handle(
        GetSharedQuotePdfQuery request,
        CancellationToken cancellationToken
    )
    {
        var (_, data, revision) = await resolver.ResolveAsync(request.Token, cancellationToken);
        if (revision is null)
        {
            throw SharedQuoteResolver.NotFound();
        }

        return QuoteDocumentFactory.Render(
            renderer,
            data.OrganizationName,
            data.Quote,
            revision,
            timeProvider
        );
    }
}
