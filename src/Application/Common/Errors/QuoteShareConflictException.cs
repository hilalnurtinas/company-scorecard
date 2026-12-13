using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Common.Errors;

/// <summary>Müşteri teklif bağlantısının 409 durumları (spec 0029 Req 1, 3); ileti kullanıcıya olduğu gibi gösterilir.</summary>
public sealed class QuoteShareConflictException : BusinessException
{
    private QuoteShareConflictException(string code, string message)
        : base(message) => Code = code;

    public string Code { get; }

    public const string NotSentMessage =
        "Müşteri bağlantısı yalnız gönderilmiş (GÖNDERİLDİ) teklif için oluşturulabilir.";

    public const string ConcurrencyMessage =
        "Bu teklifin bağlantısı aynı anda değiştirildi. Bölümü yenileyip tekrar deneyin.";

    public static QuoteShareConflictException NotSent() =>
        new(ErrorCodes.QuoteShareNotSent, NotSentMessage);

    public static QuoteShareConflictException Concurrency() =>
        new(ErrorCodes.QuoteShareConcurrencyConflict, ConcurrencyMessage);
}
