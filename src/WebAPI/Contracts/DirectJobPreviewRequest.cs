using System.ComponentModel.DataAnnotations;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>DirectJobPreviewRequest</c> (spec 0036 Req 5): açılış isteğinin müşterisiz ve
/// konusuz hâli; önizleme gövdeyle gelir (elle satırlar sorgu dizesine sığmaz). Hiçbir şey yazılmaz.
/// </summary>
public sealed class DirectJobPreviewRequest
{
    /// <summary>
    /// Sözleşme tarihi: bugünden ileri ve bugünden 24 ay öncesinden eski olamaz (kurumun saat dilimi).
    /// </summary>
    public required DateOnly Date { get; init; }

    /// <summary>tr-TR biçimi: 45.000,00 (teklif tutarı kuralı). Aylık tekrarlıda aylık bedel.</summary>
    [Required(AllowEmptyStrings = true)]
    public required string Amount { get; init; }

    /// <summary>
    /// <c>one_time</c> · <c>equal_installments</c> · <c>recurring</c> · <c>manual</c> · <c>recurring_open_ended</c>;
    /// tanımsız değer 400.
    /// </summary>
    [Required(AllowEmptyStrings = true)]
    public required string Template { get; init; }

    /// <summary>Bkz. <see cref="CreateDirectJobRequest.Installments"/>.</summary>
    public int? Installments { get; init; }

    /// <summary>YYYY-AA; sözleşme ayından önce olamaz, en fazla 12 ay ileri; <c>manual</c>'da dikkate alınmaz.</summary>
    public string? StartPeriod { get; init; }

    /// <summary>Yalnız <c>manual</c>: 1–24 satır (bkz. <see cref="CreateDirectJobRequest.Lines"/>).</summary>
    public IReadOnlyList<ManualAllocationLineBody>? Lines { get; init; }
}
