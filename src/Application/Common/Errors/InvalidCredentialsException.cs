using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Common.Errors;

/// <summary>Hatalı e-posta veya parola. İki durum da aynı istisna ve aynı mesajdır (AC-2).</summary>
public sealed class InvalidCredentialsException : BusinessException
{
    public const string UserMessage = "E-posta ya da parola hatalı.";

    public InvalidCredentialsException()
        : base(UserMessage) { }
}
