using System.ComponentModel.DataAnnotations;

namespace CompanyScorecard.WebAPI.Contracts;

/// <summary>
/// <c>contracts/openapi.json</c> → <c>TransitionQuoteRequest</c>. <see cref="Target"/> serbest dizedir
/// (<c>sent</c> · <c>revised</c> · <c>lost</c> · <c>abandoned</c>); tanımsız hedef 409
/// <c>quote.invalid_transition</c> alır (plan R4). <see cref="Version"/> teklifin açıldığı andaki
/// sürümüdür. <c>revised</c>'da <see cref="Date"/> yalnız "bugünden ileri olamaz" diye denetlenir,
/// saklanmaz (spec 0008 plan A-5).
/// </summary>
public sealed class TransitionQuoteRequest
{
    [Required(AllowEmptyStrings = true)]
    public required string Target { get; init; }

    /// <summary>Gönderim ya da kapanış tarihi (revizyon açmada denetlenir, saklanmaz).</summary>
    public required DateOnly Date { get; init; }

    /// <summary><c>price</c> · <c>competitor</c> · <c>timing</c> · <c>other</c> (lost için zorunlu).</summary>
    public string? LossReason { get; init; }

    /// <summary>En çok 500 karakter; <c>lossReason=other</c> ise zorunlu.</summary>
    public string? Note { get; init; }

    public required uint Version { get; init; }
}
