using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Jobs;
using CompanyScorecard.Application.Features.Jobs.Rules;
using CompanyScorecard.Application.Features.Quotes.Commands.WinQuote;
using CompanyScorecard.Application.Features.Quotes.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Users;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Quotes.Queries.GetWinPreview;

/// <summary>
/// Kazanma gelir planı önizlemesi (Sahip, Satış; spec 0011 Req 6, plan R7): kazanmayla aynı doğrulama
/// (durum 409, tarih ve dağıtım alan hataları); sözleşme tutarı geçerli (son gönderilmiş) sürümün
/// tutarıdır (aylık tekrarlıda tutar × ay). Hiçbir şey yazılmaz. Önyüz tutar hesaplamaz (yasak 7): satırlar,
/// toplam ve fark buradan gelir. Spec 0032 plan R3: elle şablonda tarih ve şablon geçerliyse satır hatalarına
/// rağmen 200 — hatasız satırlar (dönem sırasıyla), toplam (geçersiz tutar 0), fark ve hatalar (kazanmanın 400
/// anahtarlarıyla); diğer şablonlarda alan hatası 400. Spec 0033: süresizde iş açıldığında yazılacak satırlar (kurumun bu
/// ayına göre ilk plan) ve onların toplamı.
/// </summary>
public sealed record GetWinPreviewQuery(
    Guid Id,
    DateOnly Date,
    string Template,
    int? Installments,
    string? StartPeriod,
    IReadOnlyList<ManualLineRequest>? Lines
) : IRequest<AllocationPreviewResponse>, ISecuredRequest, IWinFields
{
    public string[] Roles => [UserRoleNames.Owner, UserRoleNames.Sales];
}

/// <summary>
/// Tutarlar değişmez kültürde tam tutar (<c>416666.83</c>), dönem <c>YYYY-AA</c>. <see cref="Difference"/> =
/// sözleşme − toplam (işaretli; elle şablon dışında <c>0.00</c>); <see cref="Errors"/> yalnız elle şablonda ve
/// hata varken (alan → mesajlar).
/// </summary>
public sealed record AllocationPreviewResponse(
    string ContractAmount,
    IReadOnlyList<AllocationLineResponse> Lines,
    string Total,
    string Difference,
    IReadOnlyDictionary<string, string[]>? Errors
);

public sealed record AllocationLineResponse(string Period, string Amount);

public sealed class GetWinPreviewQueryValidator : AbstractValidator<GetWinPreviewQuery>
{
    public GetWinPreviewQueryValidator() => Include(new WinFieldsValidator());
}

public sealed class GetWinPreviewQueryHandler(
    QuoteBusinessRules rules,
    JobBusinessRules jobRules,
    IQuoteRepository quotes,
    TimeProvider timeProvider
) : IRequestHandler<GetWinPreviewQuery, AllocationPreviewResponse>
{
    public async Task<AllocationPreviewResponse> Handle(
        GetWinPreviewQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var quote = rules.EnsureFound(
            await quotes.GetWithRevisionsAsync(request.Id, cancellationToken)
        );
        rules.EnsureWinnable(quote);
        var today = OrganizationClock.Today(timeProvider);
        rules.EnsureWinDate(quote, request.Date, today);
        var currentMonth = Period.FromDate(today);

        var (template, startPeriod) = WinFieldsParser.Parse(request);
        var amount = quote.CurrentRevision.Amount;
        var evaluation =
            template == AllocationTemplate.Manual
                ? jobRules.EvaluateAllocation(
                    amount,
                    template,
                    request.Installments,
                    startPeriod,
                    request.Lines,
                    request.Date,
                    currentMonth
                )
                : jobRules.EnsureAllocation(
                    amount,
                    template,
                    request.Installments,
                    startPeriod,
                    request.Lines,
                    request.Date,
                    currentMonth
                );
        var plan = evaluation.Plan;
        return new AllocationPreviewResponse(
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
        );
    }
}
