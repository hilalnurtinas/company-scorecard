using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Collections.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Users;
using FluentValidation;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Collections.Queries.GetCollectPreview;

/// <summary>
/// Tahsilat önizlemesi (Sahip, Finans; spec 0012 Req 7, plan R7): tahsilatla aynı doğrulama (tahsil
/// edilmiş satır 409, tutar ve tarih alan hataları); kalan tutar (satır tutarı − tahsil edilen, yuvarlama
/// yok), gerçekleşmenin yazılacağı ay (tahsilat tarihinin ayı, BR-9), geçmiş ay ve kısmi işaretleri.
/// Hiçbir şey yazılmaz. Önyüz tutar hesaplamaz (yasak 7). Spec 0031: kapalı işin satırında tahsilatla aynı 409
/// <c>revenue_line.job_closed</c>.
/// </summary>
public sealed record GetCollectPreviewQuery(Guid Id, string Amount, DateOnly Date)
    : IRequest<CollectPreviewResponse>,
        ISecuredRequest,
        ICollectFields
{
    public string[] Roles => [UserRoleNames.Owner, UserRoleNames.Finance];
}

/// <summary>
/// Okunan tutar ve kalan tutar değişmez kültürde tam tutar (tam tahsilatta kalan <c>0.00</c>); ay
/// <c>YYYY-AA</c>. Onay adımı okunan tutarı gösterir, kullanıcı metnini değil (review round 2 M-1).
/// </summary>
public sealed record CollectPreviewResponse(
    string Amount,
    string Remaining,
    string ActualMonth,
    bool PastMonth,
    bool Partial
);

public sealed class GetCollectPreviewQueryValidator : AbstractValidator<GetCollectPreviewQuery>
{
    public GetCollectPreviewQueryValidator() => Include(new CollectFieldsValidator());
}

public sealed class GetCollectPreviewQueryHandler(
    CollectionBusinessRules rules,
    IRevenueLineRepository lines,
    TimeProvider timeProvider
) : IRequestHandler<GetCollectPreviewQuery, CollectPreviewResponse>
{
    public async Task<CollectPreviewResponse> Handle(
        GetCollectPreviewQuery request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();

        // Doğrulayıcı tutarın biçimini doğrulamıştır.
        if (!CollectionCodes.TryParseAmount(request.Amount, out var amount))
        {
            throw new InvalidOperationException("Önizleme alanları doğrulanmamış.");
        }

        var collectable = rules.EnsureFound(
            await lines.GetForUpdateAsync(request.Id, cancellationToken)
        );
        var (line, _, wonDate, jobStatus) = collectable;
        rules.EnsureJobActiveForCollect(jobStatus);
        rules.EnsureNotCollected(line);
        var today = OrganizationClock.Today(timeProvider);
        rules.EnsureCollection(
            line,
            amount,
            request.Date,
            null,
            today,
            wonDate,
            collectable.IsDirect
        );

        var month = Period.FromDate(request.Date);
        return new CollectPreviewResponse(
            CollectionCodes.Amount(amount),
            CollectionCodes.Amount(line.Amount - amount),
            month.ToString(),
            month < Period.FromDate(today),
            amount < line.Amount
        );
    }
}
