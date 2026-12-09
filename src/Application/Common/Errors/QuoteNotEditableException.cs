using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Common.Errors;

/// <summary>
/// Teklif TASLAK değil: gönderilmiş ya da kapatılmış teklif düzenlenemez (spec 0007 Req 1; 0006 review
/// round 1 I-3).
/// </summary>
public sealed class QuoteNotEditableException : BusinessException
{
    public const string UserMessage = "Bu teklif gönderildiği ya da kapatıldığı için düzenlenemez.";

    public QuoteNotEditableException()
        : base(UserMessage) { }
}
