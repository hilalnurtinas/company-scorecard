using System.ComponentModel.DataAnnotations;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>WinPreviewRequest</c> (spec 0032 plan R2): kazanma isteğinin sürümsüz
/// hâli; önizleme gövdeyle gelir (elle satırlar sorgu dizesine sığmaz). Hiçbir şey yazılmaz.
/// </summary>
public sealed class WinPreviewRequest
{
    /// <summary>Kazanma tarihi: bugünden ileri ve geçerli sürümün gönderim tarihinden önce olamaz.</summary>
    public required DateOnly Date { get; init; }

    /// <summary>
    /// <c>one_time</c> · <c>equal_installments</c> · <c>recurring</c> · <c>manual</c> · <c>recurring_open_ended</c>
    /// (süresiz aylık tekrarlı, spec 0033); tanımsız değer 400.
    /// </summary>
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

    /// <summary>Yalnız <c>manual</c>: 1–24 satır (bkz. <see cref="WinQuoteRequest.Lines"/>).</summary>
    public IReadOnlyList<ManualAllocationLineBody>? Lines { get; init; }
}
