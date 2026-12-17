using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Collections.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Users;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Collections.Commands.CollectRevenueLine;

/// <summary>
/// Satırı tahsil et (Sahip, Finans; spec 0012 Req 6–13). <see cref="Version"/> satırın açıldığı andaki
/// sürümüdür. Hep-ya-hiç (Req 11): <see cref="IChainTransaction"/> içinde satır tahsil edilir (kısmide
/// tutarı iner ve kalan aynı dönemde yeni BEKLİYOR satır olarak eklenir — bölme satırını Collections
/// yazar, plan R2), "Tahsil edildi" olayıyla satırın sürüm denetimli kaydında yazılır; kısmide ardından
/// "Satır bölündü" olayı yazılır. Biri yazılamazsa transaction geri alınır, hiçbiri yazılmaz. Tahsilat tarihinin ayı bu aydan önceyse
/// olay geçmiş ay düzeltmesidir (BR-12). İş ve teklif yalnız okunur. Kurum kimliği taşımaz (yasak 6). Spec 0031: kapalı
/// işin satırında 409 <c>revenue_line.job_closed</c>; eşzamanlı iş geçişini veritabanı tetikleyicisi keser (çakışma).
/// </summary>
public sealed record CollectRevenueLineCommand(
    Guid Id,
    string Amount,
    DateOnly Date,
    string? Note,
    uint Version
) : IRequest<RevenueLineDetailResponse>, ISecuredRequest, ICollectFields
{
    public string[] Roles => [UserRoleNames.Owner, UserRoleNames.Finance];
}

public sealed class CollectRevenueLineCommandValidator
    : AbstractValidator<CollectRevenueLineCommand>
{
    public CollectRevenueLineCommandValidator()
    {
        Include(new CollectFieldsValidator());
        RuleFor(x => x.Note)
            .Must(CollectFieldsValidator.IsNoteValid)
            .WithMessage(CollectionBusinessRules.NoteTooLongMessage);
    }
}

public sealed class CollectRevenueLineCommandHandler(
    CollectionBusinessRules rules,
    IRevenueLineRepository lines,
    IEventLog eventLog,
    IChainTransaction chain,
    TimeProvider timeProvider
) : IRequestHandler<CollectRevenueLineCommand, RevenueLineDetailResponse>
{
    public async Task<RevenueLineDetailResponse> Handle(
        CollectRevenueLineCommand request,
        CancellationToken cancellationToken
    )
    {
        var (_, userId) = rules.EnsureSession();

        // Doğrulayıcı tutarın biçimini doğrulamıştır.
        if (!CollectionCodes.TryParseAmount(request.Amount, out var amount))
        {
            throw new InvalidOperationException("Tahsilat alanları doğrulanmamış.");
        }

        var now = timeProvider.GetUtcNow();
        var today = OrganizationClock.Today(now);
        await chain.ExecuteAsync(
            async token =>
            {
                var collectable = rules.EnsureFound(
                    await lines.GetForUpdateAsync(request.Id, token)
                );
                var (line, jobNumber, wonDate, jobStatus) = collectable;
                rules.EnsureJobActiveForCollect(jobStatus);
                rules.EnsureNotCollected(line);
                rules.EnsureVersionIsCurrent(line, request.Version);
                rules.EnsureCollection(
                    line,
                    amount,
                    request.Date,
                    request.Note,
                    today,
                    wonDate,
                    collectable.IsDirect
                );

                var remainder = line.Collect(
                    amount,
                    request.Date,
                    request.Note,
                    userId,
                    now,
                    today,
                    wonDate
                );
                if (remainder is not null)
                {
                    lines.Add(remainder);
                }

                eventLog.Append(
                    EventLogEntry.LineCollected(line, jobNumber, remainder, today, userId, now)
                );
                await lines.UpdateAsync(line, request.Version, token);

                // "Satır bölündü" tahsilattan sonra yazılır: olay sırası eklenme sırasıdır.
                if (remainder is not null)
                {
                    eventLog.Append(
                        EventLogEntry.LineSplit(line, remainder, jobNumber, userId, now)
                    );
                    await lines.SaveAsync(token);
                }

                return line.Id;
            },
            cancellationToken
        );

        var view = rules.EnsureFound(await lines.GetDetailAsync(request.Id, cancellationToken));
        var events = await lines.ListEventsAsync(request.Id, cancellationToken);
        return RevenueLineDetailResponse.From(view, events, today);
    }
}
