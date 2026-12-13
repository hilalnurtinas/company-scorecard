using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Quotes.Rules;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Quotes.ShareLinks;

/// <summary>Müşteri bağlantısını oluşturan ve geri alan roller (spec 0029 Req 1).</summary>
public static class QuoteShareLinkWriters
{
    public static readonly string[] Roles = [UserRoleNames.Owner, UserRoleNames.Sales];
}

/// <summary>
/// Bağlantı oluştur ya da yenile (spec 0029 Req 1–3): yalnız GÖNDERİLDİ teklif; bağlantı geçerli (son gönderilmiş)
/// sürüme bağlanır. Teklifin geri alınmamış bağlantıları (süresi dolmuş olanlar dahil) aynı işlemde geri alınır;
/// biri etkinse olay "yenilendi", değilse "oluşturuldu". Bağlantı yalnız bu yanıtta döner.
/// </summary>
public sealed record CreateQuoteShareLinkCommand(Guid QuoteId)
    : IRequest<QuoteShareLinkCreated>,
        ISecuredRequest
{
    public string[] Roles => QuoteShareLinkWriters.Roles;
}

/// <summary>Bağlantı (bir kez), bağlı sürüm etiketi, oluşturma ve son geçerlilik.</summary>
public sealed record QuoteShareLinkCreated(
    string Token,
    string Revision,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt
);

public sealed class CreateQuoteShareLinkCommandHandler(
    QuoteBusinessRules rules,
    IQuoteRepository quotes,
    IQuoteShareLinkRepository links,
    IEventLog eventLog,
    IChainTransaction transaction,
    TimeProvider timeProvider
) : IRequestHandler<CreateQuoteShareLinkCommand, QuoteShareLinkCreated>
{
    public async Task<QuoteShareLinkCreated> Handle(
        CreateQuoteShareLinkCommand request,
        CancellationToken cancellationToken
    )
    {
        var (organizationId, userId) = rules.EnsureSession();
        var quote = rules.EnsureFound(
            await quotes.GetViewAsync(request.QuoteId, cancellationToken)
        );
        if (quote.Status != QuoteStatus.Sent)
        {
            throw QuoteShareConflictException.NotSent();
        }

        var now = timeProvider.GetUtcNow();
        return await transaction.ExecuteAsync(
            async ct =>
            {
                // Önce eskiler geri alınır ve kaydedilir: teklif başına tek açık bağlantı kısmi tekil indeksle
                // korunur; yeni kayıt ayrı SaveChanges'te eklenir (sıra garanti, plan 0029 adım 4).
                var open = await links.ListOpenForQuoteAsync(quote.Id, ct);
                var renewed = open.Any(l => l.StatusAt(now) == QuoteShareLinkStatus.Active);
                foreach (var old in open)
                {
                    old.Revoke(now);
                }

                await links.SaveAsync(ct);
                var (link, token) = QuoteShareLink.Create(
                    organizationId,
                    quote.Id,
                    quote.RevisionNo,
                    userId,
                    now
                );
                links.Add(link);
                eventLog.Append(
                    EventLogEntry.QuoteShareLinkEvent(
                        renewed
                            ? EventLogType.QuoteShareLinkRenewed
                            : EventLogType.QuoteShareLinkCreated,
                        link,
                        userId,
                        now
                    )
                );
                await links.SaveAsync(ct);
                return new QuoteShareLinkCreated(
                    token,
                    QuoteRevision.LabelOf(link.RevisionNo),
                    link.CreatedAt,
                    link.ExpiresAt
                );
            },
            cancellationToken
        );
    }
}

/// <summary>Bağlantıyı geri al (spec 0029 Req 3): etkin bağlantı hemen geçersizleşir; etkin bağlantı yoksa "bulunamadı".</summary>
public sealed record RevokeQuoteShareLinkCommand(Guid QuoteId) : IRequest, ISecuredRequest
{
    public string[] Roles => QuoteShareLinkWriters.Roles;
}

public sealed class RevokeQuoteShareLinkCommandHandler(
    QuoteBusinessRules rules,
    IQuoteRepository quotes,
    IQuoteShareLinkRepository links,
    IEventLog eventLog,
    TimeProvider timeProvider
) : IRequestHandler<RevokeQuoteShareLinkCommand>
{
    public async Task Handle(
        RevokeQuoteShareLinkCommand request,
        CancellationToken cancellationToken
    )
    {
        var (_, userId) = rules.EnsureSession();
        var quote = rules.EnsureFound(
            await quotes.GetViewAsync(request.QuoteId, cancellationToken)
        );
        var now = timeProvider.GetUtcNow();
        var open = await links.ListOpenForQuoteAsync(quote.Id, cancellationToken);
        var active = rules.EnsureFound(
            open.FirstOrDefault(l => l.StatusAt(now) == QuoteShareLinkStatus.Active)
        );
        foreach (var link in open)
        {
            link.Revoke(now);
        }

        eventLog.Append(
            EventLogEntry.QuoteShareLinkEvent(
                EventLogType.QuoteShareLinkRevoked,
                active,
                userId,
                now
            )
        );
        await links.SaveAsync(cancellationToken);
    }
}

/// <summary>Panelin bağlantı durumu (spec 0029 Req 3; dört rol): etkin bağlantı yoksa null.</summary>
public sealed record GetQuoteShareLinkQuery(Guid QuoteId)
    : IRequest<QuoteShareLinkStatusResponse?>,
        ISecuredRequest
{
    public string[] Roles => [.. UserRoleNames.All];
}

/// <summary>Bağlı sürüm etiketi, oluşturma, son geçerlilik ve oluşturanın adı; bağlantı yok.</summary>
public sealed record QuoteShareLinkStatusResponse(
    string Revision,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    string CreatedByName
);

public sealed class GetQuoteShareLinkQueryHandler(
    QuoteBusinessRules rules,
    IQuoteRepository quotes,
    IQuoteShareLinkRepository links,
    TimeProvider timeProvider
) : IRequestHandler<GetQuoteShareLinkQuery, QuoteShareLinkStatusResponse?>
{
    public async Task<QuoteShareLinkStatusResponse?> Handle(
        GetQuoteShareLinkQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var quote = rules.EnsureFound(
            await quotes.GetViewAsync(request.QuoteId, cancellationToken)
        );
        var view = await links.FindActiveAsync(
            quote.Id,
            timeProvider.GetUtcNow(),
            cancellationToken
        );
        return view is null
            ? null
            : new QuoteShareLinkStatusResponse(
                QuoteRevision.LabelOf(view.RevisionNo),
                view.CreatedAt,
                view.ExpiresAt,
                view.CreatedByName
            );
    }
}
