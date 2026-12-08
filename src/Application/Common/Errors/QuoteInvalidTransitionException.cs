using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Common.Errors;

/// <summary>
/// İstenen durum geçişi BR-1'de (spec 0007, Req 4) tanımlı değil — tanımsız hedef dahil (plan R4):
/// teklif ve olay kaydı değişmez.
/// </summary>
public sealed class QuoteInvalidTransitionException : BusinessException
{
    public const string UserMessage = "Bu teklifin durumu bu şekilde değiştirilemez.";

    public QuoteInvalidTransitionException()
        : base(UserMessage) { }
}
