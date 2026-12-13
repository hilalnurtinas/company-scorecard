using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.Application.Features.Quotes;

/// <summary>
/// Teklif; tutar sunucuda biçimlenir ve yuvarlanır (Req 3): <see cref="Amount"/> değişmez kültürde tam
/// tutar (<c>1250000.50</c>), <see cref="AmountWhole"/> kuruşsuz <c>AwayFromZero</c>
/// (<c>1250001</c>). <see cref="Version"/> düzenlemede geri gönderilir (iyimser kilit). Geçiş bilgileri
/// spec 0007'dendir; <see cref="AgeDays"/> yalnız açık tekliflerde, kurumun bugününe ve ilk gönderime
/// göre (spec 0008 Req 8). Spec 0008: konu, tutar, geçerlilik, not ve <see cref="SentDate"/> geçerli
/// (son gönderilmiş) sürümdendir; <see cref="CurrentRevision"/> onun etiketidir; REVİZYONDA'da
/// <see cref="DraftRevision"/> taslak sürümdür. Spec 0011: kazanılmış teklifte <see cref="JobNumber"/>. Spec 0030:
/// GÖNDERİLDİ teklifte geçerli sürümün müşteri kararı (<see cref="CustomerDecision"/>; yalnız tür, ad yok).
/// </summary>
public sealed record QuoteResponse(
    Guid Id,
    string Number,
    string CurrentRevision,
    QuoteStatus Status,
    Guid CustomerId,
    string CustomerTitle,
    string Subject,
    string Amount,
    string AmountWhole,
    DateOnly QuoteDate,
    DateOnly? ValidUntil,
    Guid AssigneeId,
    string AssigneeName,
    string? Note,
    DateTimeOffset UpdatedAt,
    uint Version,
    DateOnly? SentDate,
    DateOnly? ClosedDate,
    LossReason? LossReason,
    string? ClosingNote,
    int? AgeDays,
    DraftRevisionResponse? DraftRevision,
    string? JobNumber,
    CustomerDecisionKind? CustomerDecision = null
)
{
    public static QuoteResponse From(QuoteView view, DateOnly today)
    {
        var amount = new QuoteAmount(view.Amount);
        return new QuoteResponse(
            view.Id,
            view.Number,
            QuoteRevision.LabelOf(view.RevisionNo),
            view.Status,
            view.CustomerId,
            view.CustomerTitle,
            view.Subject,
            amount.ToInvariantString(),
            amount.WholeToInvariantString(),
            view.QuoteDate,
            view.ValidUntil,
            view.AssigneeId,
            view.AssigneeName,
            view.Note,
            view.UpdatedAt,
            view.Version,
            view.SentDate,
            view.ClosedDate,
            view.LossReason,
            view.ClosingNote,
            QuoteStatuses.IsOpen(view.Status) && view.FirstSentDate is { } firstSent
                ? QuoteAge.Days(firstSent, today)
                : null,
            view.Status == QuoteStatus.Revised
            && view.DraftRevisionNo is { } draftNo
            && view.DraftAmount is { } draftAmount
                ? DraftRevisionResponse.From(draftNo, draftAmount)
                : null,
            view.JobNumber,
            view.CustomerDecision
        );
    }
}

/// <summary>REVİZYONDA'daki taslak sürüm: etiket ve tutar (toplamlara girmez, spec 0008 Req 7).</summary>
public sealed record DraftRevisionResponse(string Revision, string Amount, string AmountWhole)
{
    public static DraftRevisionResponse From(int revisionNo, decimal amount)
    {
        var value = new QuoteAmount(amount);
        return new DraftRevisionResponse(
            QuoteRevision.LabelOf(revisionNo),
            value.ToInvariantString(),
            value.WholeToInvariantString()
        );
    }
}
