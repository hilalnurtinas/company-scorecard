using CompanyScorecard.Application.Features.Jobs.Rules;
using CompanyScorecard.Application.Features.Quotes.Commands.WinQuote;
using CompanyScorecard.Application.Features.Quotes.Queries.GetWinPreview;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Users;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Jobs.Queries.GetDirectJobPreview;

/// <summary>
/// Teklifsiz iş gelir planı önizlemesi (Sahip, Satış, Finans; spec 0036 Req 5): açılışla aynı doğrulama (sözleşme tarihi,
/// tutar, dağıtım; mesajlar "sözleşme ayı"); sözleşme tutarı girilen tutardır (aylık tekrarlıda tutar × ay). Kazanma
/// önizlemesi gibi (<see cref="GetWinPreviewQuery"/>): elle şablonda tarih, tutar ve şablon geçerliyse satır hatalarına
/// rağmen 200 — hatasız satırlar, toplam, fark ve hatalar; diğer şablonlarda alan hatası 400. Hiçbir şey yazılmaz; önyüz
/// tutar hesaplamaz (yasak 7).
/// </summary>
public sealed record GetDirectJobPreviewQuery(
    DateOnly Date,
    string Amount,
    string Template,
    int? Installments,
    string? StartPeriod,
    IReadOnlyList<ManualLineRequest>? Lines
) : IRequest<AllocationPreviewResponse>, ISecuredRequest, IDirectJobFields
{
    public string[] Roles => [UserRoleNames.Owner, UserRoleNames.Sales, UserRoleNames.Finance];
}

public sealed class GetDirectJobPreviewQueryValidator : AbstractValidator<GetDirectJobPreviewQuery>
{
    public GetDirectJobPreviewQueryValidator(TimeProvider timeProvider) =>
        Include(new DirectJobFieldsValidator(timeProvider));
}

public sealed class GetDirectJobPreviewQueryHandler(
    JobBusinessRules rules,
    TimeProvider timeProvider
) : IRequestHandler<GetDirectJobPreviewQuery, AllocationPreviewResponse>
{
    public Task<AllocationPreviewResponse> Handle(
        GetDirectJobPreviewQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var amount = DirectJobAmount.Parse(request);
        var (template, startPeriod) = WinFieldsParser.Parse(request);
        var currentMonth = Period.FromDate(OrganizationClock.Today(timeProvider));
        var evaluation =
            template == AllocationTemplate.Manual
                ? rules.EvaluateAllocation(
                    amount,
                    template,
                    request.Installments,
                    startPeriod,
                    request.Lines,
                    request.Date,
                    currentMonth,
                    AllocationAnchor.ContractMonth
                )
                : rules.EnsureAllocation(
                    amount,
                    template,
                    request.Installments,
                    startPeriod,
                    request.Lines,
                    request.Date,
                    currentMonth,
                    AllocationAnchor.ContractMonth
                );
        var plan = evaluation.Plan;
        return Task.FromResult(
            new AllocationPreviewResponse(
                JobCodes.Amount(plan.ContractAmount),
                [
                    .. plan.EnteredLines.Select(l => new AllocationLineResponse(
                        l.Period.ToString(),
                        JobCodes.Amount(l.Amount)
                    )),
                ],
                JobCodes.Amount(plan.EnteredTotal),
                JobCodes.Amount(plan.Difference),
                evaluation.Errors.Count == 0 ? null : evaluation.Errors
            )
        );
    }
}
