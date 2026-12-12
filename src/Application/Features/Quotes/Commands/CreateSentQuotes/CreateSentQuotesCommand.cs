using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Quotes.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Quotes.Commands.CreateSentQuotes;

/// <summary>Aktarılan bir açık teklif: müşteri, sorumlu, içerik ve gönderim tarihi (doğrulanmış).</summary>
public sealed record SentQuoteDraft(
    Guid CustomerId,
    Guid AssigneeUserId,
    QuoteContent Content,
    DateOnly SentDate
);

/// <summary>
/// Toplu açık teklif (spec 0022 Req 6; Sahip, Satış). Yalnız Excel aktarımının zinciri içinden gönderilir: alanlar
/// aktarımda doğrulanmıştır. Numaralar dosya sırasıyla tek seferde ayrılır; her teklif TASLAK açılıp aynı işlemde
/// gönderilir. Oluşturma olayları ilk kayıtta, gönderim geçişi ve olayları ikinci kayıtta yazılır (aynı kayıttaki
/// olayların ekleme sırası belirsizdir — Known traps). Teklif tablosuna yalnız Quotes modülü yazar.
/// </summary>
public sealed record CreateSentQuotesCommand(IReadOnlyList<SentQuoteDraft> Quotes)
    : IRequest<int>,
        ISecuredRequest
{
    public string[] Roles => [UserRoleNames.Owner, UserRoleNames.Sales];
}

public sealed class CreateSentQuotesCommandHandler(
    QuoteBusinessRules rules,
    IQuoteRepository quotes,
    IEventLog eventLog,
    TimeProvider timeProvider
) : IRequestHandler<CreateSentQuotesCommand, int>
{
    public async Task<int> Handle(
        CreateSentQuotesCommand request,
        CancellationToken cancellationToken
    )
    {
        var (organizationId, userId) = rules.EnsureSession();
        var now = timeProvider.GetUtcNow();
        var drafts = request.Quotes;
        var created = await quotes.AddRangeWithNextNumbersAsync(
            organizationId,
            OrganizationClock.Year(now),
            drafts.Count,
            numbers =>
                [
                    .. numbers.Select(
                        (number, i) =>
                        {
                            var quote = Quote.Create(
                                organizationId,
                                number,
                                drafts[i].CustomerId,
                                drafts[i].AssigneeUserId,
                                drafts[i].Content,
                                now
                            );
                            eventLog.Append(EventLogEntry.QuoteCreated(quote, userId, now));
                            return quote;
                        }
                    ),
                ],
            cancellationToken
        );

        for (var i = 0; i < created.Count; i++)
        {
            created[i].Send(drafts[i].SentDate, now);
            eventLog.Append(
                EventLogEntry.QuoteTransitioned(created[i], QuoteStatus.Draft, userId, now)
            );
        }

        await quotes.SaveTrackedAsync(cancellationToken);
        return created.Count;
    }
}
