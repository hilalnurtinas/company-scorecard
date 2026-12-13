namespace CompanyScorecard.Application.Common.Persistence;

/// <summary>
/// ADR-0010: oturumsuz müşteri sayfasında bağlantının hangi kuruma ve teklife ait olduğunu bağlantı özetiyle kurumlar
/// arası bulur (kiracı filtresinin üçüncü dar istisnası). Yalnız en az alanlar döner; içerik okunmaz.
/// </summary>
public interface IQuoteShareLinkLookup
{
    Task<QuoteShareLinkCredential?> FindByTokenHashAsync(
        string tokenHash,
        CancellationToken cancellationToken
    );
}

/// <summary>Bağlantının kimliği, kurumu, teklifi, bağlı sürümü, son geçerliliği ve geri alınma zamanı.</summary>
public sealed record QuoteShareLinkCredential(
    Guid Id,
    Guid OrganizationId,
    Guid QuoteId,
    int RevisionNo,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? RevokedAt
);

/// <summary>
/// ADR-0010: müşteri sayfasının içeriğini bağlantının kurumuna bağlı ayrı bir bağlamla, o kurumun kiracı filtresi
/// altında okur (filtre atlamaz). Teklif yoksa null.
/// </summary>
public interface ISharedQuoteReader
{
    Task<SharedQuoteData?> ReadAsync(
        Guid organizationId,
        Guid quoteId,
        CancellationToken cancellationToken
    );
}

/// <summary>Kurum adı, teklifin okuma görünümü, sürümleri ve müşteri kararları (spec 0030).</summary>
public sealed record SharedQuoteData(
    string OrganizationName,
    QuoteView Quote,
    QuoteRevisionsView Revisions,
    IReadOnlyList<CustomerDecisionView> Decisions
);
