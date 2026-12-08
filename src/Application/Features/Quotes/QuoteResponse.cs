using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.Application.Features.Quotes;

/// <summary>
/// Teklif; tutar sunucuda biçimlenir ve yuvarlanır (Req 3): <see cref="Amount"/> değişmez kültürde tam
/// tutar (<c>1250000.50</c>), <see cref="AmountWhole"/> kuruşsuz <c>AwayFromZero</c>
/// (<c>1250001</c>). <see cref="Version"/> düzenlemede geri gönderilir (iyimser kilit). Geçiş bilgileri
/// spec 0007'dendir; <see cref="AgeDays"/> yalnız açık tekliflerde, kurumun bugününe göre.
/// </summary>
public sealed record QuoteResponse(
    Guid Id,
    string Number,
    string Revision,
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
    int? AgeDays
)
{
    public static QuoteResponse From(QuoteView view, DateOnly today)
    {
        var amount = new QuoteAmount(view.Amount);
        return new QuoteResponse(
            view.Id,
            view.Number,
            "R" + view.RevisionNo.ToString(System.Globalization.CultureInfo.InvariantCulture),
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
            QuoteStatuses.IsOpen(view.Status) && view.SentDate is { } sentDate
                ? QuoteAge.Days(sentDate, today)
                : null
        );
    }
}
