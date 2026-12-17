using System.ComponentModel.DataAnnotations;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>CreateDirectJobRequest</c> (spec 0036): teklifsiz, doğrudan sözleşmeden iş. Boş
/// konu/tutar/şablon model bağlamada değil, doğrulayıcıda alan mesajıyla reddedilir (<c>AllowEmptyStrings</c>). Kurum
/// kimliği yoktur (yasak 6).
/// </summary>
public sealed class CreateDirectJobRequest
{
    /// <summary>Kurumun mevcut müşterisi.</summary>
    public required Guid CustomerId { get; init; }

    /// <summary>Konu: kırpılır, ardışık boşluk teke iner; 1–200 karakter.</summary>
    [Required(AllowEmptyStrings = true)]
    public required string Subject { get; init; }

    /// <summary>
    /// Sözleşme tarihi: bugünden ileri ve bugünden 24 ay öncesinden eski olamaz (kurumun saat dilimi).
    /// </summary>
    public required DateOnly Date { get; init; }

    /// <summary>
    /// tr-TR biçimi: 45.000,00; en az 0,01, en çok 2 ondalık, en çok 999.999.999.999,99 (teklif tutarı kuralı). Aylık
    /// tekrarlıda aylık bedel.
    /// </summary>
    [Required(AllowEmptyStrings = true)]
    public required string Amount { get; init; }

    /// <summary>
    /// <c>one_time</c> · <c>equal_installments</c> · <c>recurring</c> · <c>manual</c> · <c>recurring_open_ended</c>;
    /// tanımsız değer 400.
    /// </summary>
    [Required(AllowEmptyStrings = true)]
    public required string Template { get; init; }

    /// <summary>
    /// <c>equal_installments</c>: taksit sayısı 2–12; <c>recurring</c>: ay sayısı 2–24 (girilen tutar aylık bedeldir,
    /// sözleşme = tutar × ay); diğerlerinde dikkate alınmaz.
    /// </summary>
    public int? Installments { get; init; }

    /// <summary>YYYY-AA; sözleşme ayından önce olamaz, en fazla 12 ay ileri; <c>manual</c>'da dikkate alınmaz.</summary>
    public string? StartPeriod { get; init; }

    /// <summary>
    /// Yalnız <c>manual</c>: 1–24 satır; dönem sözleşme ayı ile +23 ay arası ve tekil, tutar en az 0.01 ve en çok 2
    /// ondalık, toplam sözleşme tutarına tam eşit.
    /// </summary>
    public IReadOnlyList<ManualAllocationLineBody>? Lines { get; init; }
}
