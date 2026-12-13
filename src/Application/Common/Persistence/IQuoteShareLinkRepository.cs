using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.Application.Common.Persistence;

/// <summary>
/// Müşteri teklif bağlantıları (spec 0029), oturumdaki kurumun kiracı filtresi altında. Teklif başına tek etkin
/// (geri alınmamış) bağlantı veritabanında tekil kısmi indeksle korunur; eşzamanlı ikinci oluşturma
/// <c>QuoteShareConflictException.Concurrency</c>.
/// </summary>
public interface IQuoteShareLinkRepository
{
    /// <summary>Teklifin geri alınmamış bağlantıları (süresi dolmuş olabilir), izlenir.</summary>
    Task<IReadOnlyList<QuoteShareLink>> ListOpenForQuoteAsync(
        Guid quoteId,
        CancellationToken cancellationToken
    );

    /// <summary>Panel için etkin (geri alınmamış, süresi dolmamış) bağlantı ve oluşturanın adı; yoksa null.</summary>
    Task<QuoteShareLinkView?> FindActiveAsync(
        Guid quoteId,
        DateTimeOffset now,
        CancellationToken cancellationToken
    );

    void Add(QuoteShareLink link);

    Task SaveAsync(CancellationToken cancellationToken);
}

/// <summary>Etkin bağlantının paneldeki görünümü (spec 0029 Req 3): bağlantının kendisi yok.</summary>
public sealed record QuoteShareLinkView(
    int RevisionNo,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    string CreatedByName
);
