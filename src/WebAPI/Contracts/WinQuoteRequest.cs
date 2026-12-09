using System.ComponentModel.DataAnnotations;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>WinQuoteRequest</c> (spec 0011). <see cref="Template"/> serbest
/// dizedir (<c>one_time</c> · <c>equal_installments</c>); tanımsız değer 400. <see cref="Version"/>
/// teklifin açıldığı andaki sürümüdür.
/// </summary>
public sealed class WinQuoteRequest
{
    /// <summary>Kazanma tarihi: bugünden ileri ve geçerli sürümün gönderim tarihinden önce olamaz.</summary>
    public required DateOnly Date { get; init; }

    [Required(AllowEmptyStrings = true)]
    public required string Template { get; init; }

    /// <summary><c>equal_installments</c> için zorunlu, 2–12; her taksit en az 0.01.</summary>
    public int? Installments { get; init; }

    /// <summary>YYYY-AA; kazanma ayından önce olamaz, en fazla 12 ay ileri.</summary>
    [Required(AllowEmptyStrings = true)]
    public required string StartPeriod { get; init; }

    public required uint Version { get; init; }
}
