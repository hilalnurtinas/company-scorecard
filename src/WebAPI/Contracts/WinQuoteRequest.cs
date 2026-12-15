using System.ComponentModel.DataAnnotations;
using CompanyScorecard.Application.Features.Jobs;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>WinQuoteRequest</c> (spec 0011, 0032, 0033). <see cref="Template"/> serbest
/// dizedir (<c>one_time</c> · <c>equal_installments</c> · <c>recurring</c> · <c>manual</c> ·
/// <c>recurring_open_ended</c>); tanımsız değer 400. <see cref="Version"/> teklifin açıldığı andaki sürümüdür.
/// </summary>
public sealed class WinQuoteRequest
{
    /// <summary>Kazanma tarihi: bugünden ileri ve geçerli sürümün gönderim tarihinden önce olamaz.</summary>
    public required DateOnly Date { get; init; }

    [Required(AllowEmptyStrings = true)]
    public required string Template { get; init; }

    /// <summary>
    /// <c>equal_installments</c>: taksit sayısı 2–12, her taksit en az 0.01; <c>recurring</c>: ay sayısı 2–24
    /// (geçerli tutar aylık bedeldir, sözleşme = tutar × ay); diğerlerinde dikkate alınmaz;
    /// <c>recurring_open_ended</c>'da dikkate alınmaz.
    /// </summary>
    public int? Installments { get; init; }

    /// <summary>YYYY-AA; kazanma ayından önce olamaz, en fazla 12 ay ileri; <c>manual</c>'da dikkate alınmaz.</summary>
    public string? StartPeriod { get; init; }

    /// <summary>
    /// Yalnız <c>manual</c>: 1–24 satır; dönem kazanma ayı ile +23 ay arası ve tekil, tutar en az 0.01 ve en
    /// çok 2 ondalık, toplam sözleşme tutarına tam eşit.
    /// </summary>
    public IReadOnlyList<ManualAllocationLineBody>? Lines { get; init; }

    public required uint Version { get; init; }
}

/// <summary><c>contracts/openapi.json</c> → <c>ManualAllocationLine</c> (spec 0032 Req 4, 5).</summary>
public sealed class ManualAllocationLineBody
{
    /// <summary>YYYY-AA; boş dize "Dönem seçin."</summary>
    [Required(AllowEmptyStrings = true)]
    public required string Period { get; init; }

    /// <summary>tr-TR biçimi: 375.000,15</summary>
    [Required(AllowEmptyStrings = true)]
    public required string Amount { get; init; }

    public static IReadOnlyList<ManualLineRequest>? ToRequest(
        IReadOnlyList<ManualAllocationLineBody?>? lines
    ) =>
        // `"lines": [null]` model doğrulamasından geçer (koleksiyon öğesine örtük Required yok); null öğe boş
        // satır olarak eşlenir ve alan hatasına düşer (review round 1 L-1).
        lines?.Select(l => new ManualLineRequest(l?.Period, l?.Amount)).ToList();
}
