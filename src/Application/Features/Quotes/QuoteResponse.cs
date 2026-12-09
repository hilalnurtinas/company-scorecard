using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.Application.Features.Quotes;

/// <summary>
/// Teklif; tutar sunucuda biçimlenir ve yuvarlanır (Req 3): <see cref="Amount"/> değişmez kültürde tam
/// tutar (<c>1250000.50</c>), <see cref="AmountWhole"/> kuruşsuz <c>AwayFromZero</c>
/// (<c>1250001</c>). <see cref="Version"/> düzenlemede geri gönderilir (iyimser kilit).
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
    uint Version
)
{
    public static QuoteResponse From(QuoteView view)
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
            view.Version
        );
    }
}
