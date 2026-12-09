using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Jobs;
using CompanyScorecard.Application.Features.Jobs.Rules;
using CompanyScorecard.Application.Features.Quotes.Commands.WinQuote;
using CompanyScorecard.Application.Features.Quotes.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Users;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Quotes.Queries.GetWinPreview;

/// <summary>
/// Kazanma gelir planı önizlemesi (Sahip, Satış; spec 0011 Req 6, plan R7): kazanmayla aynı doğrulama
/// (durum 409, tarih ve dağıtım alan hataları); sözleşme tutarı geçerli (son gönderilmiş) sürümün
/// tutarıdır. Hiçbir şey yazılmaz. Önyüz tutar hesaplamaz (yasak 7): satırlar ve toplam buradan gelir.
/// </summary>
public sealed record GetWinPreviewQuery(
    Guid Id,
    DateOnly Date,
    string Template,
    int? Installments,
    string StartPeriod
) : IRequest<AllocationPreviewResponse>, ISecuredRequest, IWinFields
{
    public string[] Roles => [UserRoleNames.Owner, UserRoleNames.Sales];
}

/// <summary>Tutarlar değişmez kültürde tam tutar (<c>416666.83</c>), dönem <c>YYYY-AA</c>.</summary>
public sealed record AllocationPreviewResponse(
    string ContractAmount,
    IReadOnlyList<AllocationLineResponse> Lines,
    string Total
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
        rules.EnsureWinDate(quote, request.Date, OrganizationClock.Today(timeProvider));

        // Doğrulayıcı şablon kodunu ve dönem biçimini doğrulamıştır.
        if (
            !JobCodes.TryParseTemplate(request.Template, out var template)
            || !Period.TryParse(request.StartPeriod, out var startPeriod)
        )
        {
            throw new InvalidOperationException("Önizleme alanları doğrulanmamış.");
        }

        var amount = quote.CurrentRevision.Amount;
        var plan = jobRules.EnsureAllocation(
            amount,
            template,
            request.Installments,
            startPeriod,
            request.Date
        );
        return new AllocationPreviewResponse(
            JobCodes.Amount(amount),
            [
                .. plan.Lines.Select(l => new AllocationLineResponse(
                    l.Period.ToString(),
                    JobCodes.Amount(l.Amount)
                )),
            ],
            JobCodes.Amount(plan.Total)
        );
    }
}
