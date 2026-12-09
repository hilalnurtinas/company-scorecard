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
/// reddedilir. TASLAK olmayan teklif düzenlenemez (spec 0007 Req 1). Kurum kimliği taşımaz (yasak 6).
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
        await rules.EnsureCustomerExistsAsync(request.CustomerId, cancellationToken);
        await rules.EnsureAssigneeAsync(
            request.AssigneeId,
            isBeingAssigned: request.AssigneeId != quote.AssigneeUserId,
            cancellationToken
        );

        var now = timeProvider.GetUtcNow();
        quote.UpdateDraft(
            request.CustomerId,
            request.AssigneeId,
            new QuoteContent(
                request.Subject,
                QuoteAmount.Parse(request.Amount),
                request.QuoteDate,
                request.ValidUntil,
                request.Note
            ),
            now
        );
        await quotes.UpdateAsync(quote, request.Version, cancellationToken);
        var view = rules.EnsureFound(await quotes.GetViewAsync(quote.Id, cancellationToken));
        return QuoteResponse.From(view, OrganizationClock.Today(now));
    }
}
