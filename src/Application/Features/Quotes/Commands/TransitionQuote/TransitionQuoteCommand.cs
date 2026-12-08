using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Quotes.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Quotes.Commands.TransitionQuote;

/// <summary>
/// Teklif durum geçişi (Sahip, Satış; spec 0007 Req 1–4, 6, 7): <c>sent</c> · <c>lost</c> ·
/// <c>abandoned</c>; spec 0008: <c>revised</c> (GÖNDERİLDİ → REVİZYONDA, revizyon açılır) ve REVİZYONDA'da
/// <c>sent</c> (revizyon gönderilir). <see cref="Target"/> serbest dizedir; tanımsız hedef ve tablo dışı geçiş 409
/// <c>quote.invalid_transition</c> (plan R4). <see cref="Version"/> teklifin açıldığı andaki sürümüdür
/// (plan R3). Geçiş ve olay satırı tek kayıtta yazılır (plan R2). Kurum kimliği taşımaz (yasak 6).
/// </summary>
public sealed record TransitionQuoteCommand(
    Guid Id,
    string Target,
    DateOnly Date,
    string? LossReason,
    string? Note,
    uint Version
) : IRequest<QuoteResponse>, ISecuredRequest
{
    public string[] Roles => [UserRoleNames.Owner, UserRoleNames.Sales];
}

public sealed class TransitionQuoteCommandHandler(
    QuoteBusinessRules rules,
    IQuoteRepository quotes,
    IEventLog eventLog,
    TimeProvider timeProvider
) : IRequestHandler<TransitionQuoteCommand, QuoteResponse>
{
    public async Task<QuoteResponse> Handle(
        TransitionQuoteCommand request,
        CancellationToken cancellationToken
    )
    {
        var (_, userId) = rules.EnsureSession();
        var quote = rules.EnsureFound(
            await quotes.GetForUpdateAsync(request.Id, cancellationToken)
        );
        rules.EnsureVersionIsCurrent(quote, request.Version);
        var target = rules.EnsureTransitionAllowed(quote, request.Target);
        var now = timeProvider.GetUtcNow();
        var today = OrganizationClock.Today(now);
        rules.EnsureTransitionDate(quote, target, request.Date, today);

        var from = quote.Status;
        switch (target)
        {
            case QuoteStatus.Sent when from == QuoteStatus.Revised:
                quote.SendRevision(request.Date, now);
                break;
            case QuoteStatus.Sent:
                quote.Send(request.Date, now);
                break;
            case QuoteStatus.Revised:
                quote.OpenRevision(request.Date, now);
                break;
            case QuoteStatus.Lost:
                // Doğrulayıcı "lost" için nedeni zorunlu ve tanımlı kılmıştır.
                if (!QuoteCodes.TryParseLossReason(request.LossReason, out var reason))
                {
                    throw new InvalidOperationException("Kayıp nedeni doğrulanmamış.");
                }

                quote.Lose(reason, request.Note, request.Date, now);
                break;
            case QuoteStatus.Abandoned:
                quote.Abandon(request.Note, request.Date, now);
                break;
            default:
                throw new InvalidOperationException("Geçiş hedefi işlenmiyor.");
        }

        eventLog.Append(EventLogEntry.QuoteTransitioned(quote, from, userId, now));
        await quotes.UpdateAsync(quote, request.Version, cancellationToken);
        var view = rules.EnsureFound(await quotes.GetViewAsync(quote.Id, cancellationToken));
        return QuoteResponse.From(view, today);
    }
}
