using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.Application.Common.Persistence;

/// <summary>
/// ADR-0010 (spec 0030 güncellemesi): müşteri kararını bağlantının kurumuna bağlı ayrı bir bağlamla, o kurumun kiracı
/// filtresi altında yazar (filtre atlamaz). Karar ve olay kaydı tek kayıtta yazılır.
/// </summary>
public interface ISharedQuoteDecisionWriter
{
    Task<SharedQuoteDecisionWriteResult> WriteAsync(
        CustomerDecision decision,
        CancellationToken cancellationToken
    );
}

/// <summary>Yazımın sonucu: yazıldı · sürüm için karar zaten var · teklif artık açık değil ya da sürüm değişti.</summary>
public enum SharedQuoteDecisionWriteResult
{
    Written = 1,
    AlreadyDecided = 2,
    QuoteNotOpen = 3,
}
