using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Quotes.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Quotes.Commands.UpdateQuote;

/// <summary>
/// TASLAK teklifin numara ve sürüm dışındaki tüm alanlarını düzenler (Sahip, Satış; Req 4): R0 yerinde
/// değişir. <see cref="Version"/> teklifin açıldığı andaki sürümüdür; arada başkası kaydetmişse
/// reddedilir. TASLAK olmayan teklif düzenlenemez (spec 0007 Req 1). REVİZYONDA'da yalnız taslak sürümün
/// alanları (konu, tutar, geçerlilik tarihi, not) değişir; müşteri, sorumlu ya da teklif tarihi farklıysa
/// alan hatası (spec 0008 Req 2, plan R6). Taslak kaydı olay değildir (Req 10). Kurum kimliği taşımaz
/// (yasak 6).
/// </summary>
public sealed record UpdateQuoteCommand(
    Guid Id,
    Guid CustomerId,
    string Subject,
    string Amount,
    DateOnly QuoteDate,
    DateOnly? ValidUntil,
    Guid AssigneeId,
    string? Note,
    uint Version
) : IRequest<QuoteResponse>, ISecuredRequest, IQuoteFields
{
    public string[] Roles => [UserRoleNames.Owner, UserRoleNames.Sales];

    DateOnly? IQuoteFields.QuoteDate => QuoteDate;
}

public sealed class UpdateQuoteCommandHandler(
    QuoteBusinessRules rules,
    IQuoteRepository quotes,
    TimeProvider timeProvider
) : IRequestHandler<UpdateQuoteCommand, QuoteResponse>
{
    public async Task<QuoteResponse> Handle(
        UpdateQuoteCommand request,
        CancellationToken cancellationToken
    )
    {
        rules.EnsureSession();
        var quote = rules.EnsureFound(
            await quotes.GetForUpdateAsync(request.Id, cancellationToken)
        );
        rules.EnsureVersionIsCurrent(quote, request.Version);
        rules.EnsureEditable(quote);
        var now = timeProvider.GetUtcNow();
        var content = new QuoteContent(
            request.Subject,
            QuoteAmount.Parse(request.Amount),
            request.QuoteDate,
            request.ValidUntil,
            request.Note
        );
        if (quote.Status == QuoteStatus.Revised)
        {
            rules.EnsureQuoteFieldsUnchanged(
                quote,
                request.CustomerId,
                request.AssigneeId,
                request.QuoteDate
            );
            quote.UpdateRevision(content, now);
            return await SaveAsync(quote, request.Version, now, cancellationToken);
        }

        await rules.EnsureCustomerExistsAsync(request.CustomerId, cancellationToken);
        await rules.EnsureAssigneeAsync(
            request.AssigneeId,
            isBeingAssigned: request.AssigneeId != quote.AssigneeUserId,
            cancellationToken
        );

        quote.UpdateDraft(request.CustomerId, request.AssigneeId, content, now);
        return await SaveAsync(quote, request.Version, now, cancellationToken);
    }

    private async Task<QuoteResponse> SaveAsync(
        Quote quote,
        uint version,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        await quotes.UpdateAsync(quote, version, cancellationToken);
        var view = rules.EnsureFound(await quotes.GetViewAsync(quote.Id, cancellationToken));
        return QuoteResponse.From(view, OrganizationClock.Today(now));
    }
}
