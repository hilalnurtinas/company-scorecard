using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Common.Errors;

/// <summary>
/// Kurum içinde aynı unvanlı (Türkçe büyük/küçük harf ve boşluk düzeltmesinden sonra) bir kart var
/// (spec 0005, Req 3). Mevcut kartın kimliği ve unvanı kullanıcıya "Kartı aç" için döner; mesaj
/// değeri içermez.
/// </summary>
public sealed class DuplicateCustomerTitleException(Guid existingCustomerId, string existingTitle)
    : BusinessException(UserMessage)
{
    public const string UserMessage = "Bu unvanla bir müşteri zaten var.";

    public Guid ExistingCustomerId { get; } = existingCustomerId;

    public string ExistingTitle { get; } = existingTitle;
}
