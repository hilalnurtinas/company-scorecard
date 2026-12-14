using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Collections.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Users;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Collections.Commands.ReverseCollection;

/// <summary>
/// Tahsilatı geri al (Sahip, Finans; spec 0013 Req 3–10). <see cref="Version"/> satırın açıldığı andaki
/// sürümüdür. Hep-ya-hiç (Req 9): <see cref="IChainTransaction"/> içinde satır BEKLİYOR'a döner, geri alma
/// kaydı (gerekçe, geri alınan not) eklenir ve "Tahsilat geri alındı" olayı satırın sürüm denetimli
/// kaydında yazılır; biri yazılamazsa hiçbiri yazılmaz. Sıra: bulunamadı (başka kurumun satırı aynı
/// yanıt) → tahsil edilmemiş (409 <c>revenue_line.not_collected</c>) → sürüm (409). Gerekçe ve not olay
/// kaydına, loglara ve hata yanıtına yazılmaz (Req 7). Spec 0031: kapalı işin satırında, tahsil edilmemiş satırdan
/// önce 409 <c>revenue_line.job_closed</c>. İş ve teklif yalnız okunur. Kurum kimliği taşımaz
/// (yasak 6).
/// </summary>
public sealed record ReverseCollectionCommand(Guid Id, string? Reason, uint Version)
    : IRequest<RevenueLineDetailResponse>,
        ISecuredRequest
{
    public string[] Roles => [UserRoleNames.Owner, UserRoleNames.Finance];
}

/// <summary>Gerekçe (AC-6): boş ya da yalnız boşluk, ya da kırpılmış hâli 500 karakterden uzun; mesaj değeri içermez.</summary>
public sealed class ReverseCollectionCommandValidator : AbstractValidator<ReverseCollectionCommand>
{
    public ReverseCollectionCommandValidator()
    {
        RuleFor(x => x.Reason)
            .Cascade(CascadeMode.Stop)
            .Must(reason => RevenueLine.CheckReason(reason) != ReversalReasonError.Missing)
            .WithMessage(CollectionBusinessRules.ReasonRequiredMessage)
            .Must(reason => RevenueLine.CheckReason(reason) is null)
            .WithMessage(CollectionBusinessRules.ReasonTooLongMessage);
    }
}

public sealed class ReverseCollectionCommandHandler(
    CollectionBusinessRules rules,
    IRevenueLineRepository lines,
    IEventLog eventLog,
    IChainTransaction chain,
    TimeProvider timeProvider
) : IRequestHandler<ReverseCollectionCommand, RevenueLineDetailResponse>
{
    public async Task<RevenueLineDetailResponse> Handle(
        ReverseCollectionCommand request,
        CancellationToken cancellationToken
    )
    {
        var (_, userId) = rules.EnsureSession();
        var now = timeProvider.GetUtcNow();
        var today = OrganizationClock.Today(now);
        await chain.ExecuteAsync(
            async token =>
            {
                var (line, jobNumber, _, jobStatus) = rules.EnsureFound(
                    await lines.GetForUpdateAsync(request.Id, token)
                );
                rules.EnsureJobActiveForReverse(jobStatus);
                rules.EnsureCollected(line);
                rules.EnsureVersionIsCurrent(line, request.Version);

                var reversal = line.ReverseCollection(request.Reason, userId, now);
                lines.AddReversal(reversal);

                // Tek olay: satır, geri alma kaydı ve olay aynı kayıtta (olay sırası eklenme sırasıdır).
                eventLog.Append(
                    EventLogEntry.LineCollectionReversed(
                        line,
                        reversal,
                        jobNumber,
                        today,
                        userId,
                        now
                    )
                );
                await lines.UpdateAsync(line, request.Version, token);
                return line.Id;
            },
            cancellationToken
        );

        var view = rules.EnsureFound(await lines.GetDetailAsync(request.Id, cancellationToken));
        var events = await lines.ListEventsAsync(request.Id, cancellationToken);
        return RevenueLineDetailResponse.From(view, events, today);
    }
}
