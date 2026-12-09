using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Jobs;
using CompanyScorecard.Application.Features.Jobs.Commands.CreateJobFromQuote;
using CompanyScorecard.Application.Features.Quotes.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Quotes.Commands.WinQuote;

/// <summary>
/// Teklifi kazan ve iş aç (Sahip, Satış; spec 0011 Req 1–12). <see cref="Version"/> teklifin açıldığı
/// andaki sürümüdür. Hep-ya-hiç (plan R2): <see cref="IChainTransaction"/> içinde önce Jobs'un
/// <see cref="CreateJobFromQuoteCommand"/>'ı gönderilir (sayaç, iş, satırlar — yasak 5: iş ve satırları
/// Jobs yazar), sonra teklif KAZANILDI olur, olay iş numarasıyla eklenir ve teklif sürüm denetimiyle
/// kaydedilir. Biri düşerse transaction geri alınır: teklif, iş, satırlar, olay ve sayaç değişmez. Kurum
/// kimliği taşımaz (yasak 6).
/// </summary>
public sealed record WinQuoteCommand(
    Guid Id,
    DateOnly Date,
    string Template,
    int? Installments,
    string StartPeriod,
    uint Version
) : IRequest<QuoteResponse>, ISecuredRequest, IWinFields
{
    public string[] Roles => [UserRoleNames.Owner, UserRoleNames.Sales];
}

public sealed class WinQuoteCommandHandler(
    QuoteBusinessRules rules,
    IQuoteRepository quotes,
    IEventLog eventLog,
    IChainTransaction chain,
    ISender sender,
    TimeProvider timeProvider
) : IRequestHandler<WinQuoteCommand, QuoteResponse>
{
    public async Task<QuoteResponse> Handle(
        WinQuoteCommand request,
        CancellationToken cancellationToken
    )
    {
        var (_, userId) = rules.EnsureSession();
        var quote = rules.EnsureFound(
            await quotes.GetForUpdateAsync(request.Id, cancellationToken)
        );
        rules.EnsureVersionIsCurrent(quote, request.Version);
        rules.EnsureWinnable(quote);
        var now = timeProvider.GetUtcNow();
        var today = OrganizationClock.Today(now);
        rules.EnsureWinDate(quote, request.Date, today);

        // Doğrulayıcı şablon kodunu ve dönem biçimini doğrulamıştır.
        if (
            !JobCodes.TryParseTemplate(request.Template, out var template)
            || !Period.TryParse(request.StartPeriod, out var startPeriod)
        )
        {
            throw new InvalidOperationException("Kazanma alanları doğrulanmamış.");
        }

        var from = quote.Status;
        await chain.ExecuteAsync(
            async token =>
            {
                var job = await sender.Send(
                    new CreateJobFromQuoteCommand(
                        quote.Id,
                        quote.CustomerId,
                        quote.CurrentRevision.Amount,
                        request.Date,
                        template,
                        request.Installments,
                        startPeriod
                    ),
                    token
                );
                quote.Win(request.Date, now);
                eventLog.Append(
                    EventLogEntry.QuoteWon(
                        quote,
                        from,
                        job.Number,
                        job.Template,
                        job.Installments,
                        userId,
                        now
                    )
                );
                await quotes.UpdateAsync(quote, request.Version, token);
                return job;
            },
            cancellationToken
        );
        var view = rules.EnsureFound(await quotes.GetViewAsync(quote.Id, cancellationToken));
        return QuoteResponse.From(view, today);
    }
}
