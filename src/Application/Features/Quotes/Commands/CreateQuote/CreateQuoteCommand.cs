using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Quotes.Rules;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Quotes.Commands.CreateQuote;

/// <summary>
/// Yeni teklif (Sahip, Satış): TASLAK, R0 ve <c>TKF-YYYY-NNN</c> (Req 1, 2). Teklif tarihi yoksa kurumun
/// bugünü, sorumlu yoksa oluşturan kullanıcı. Kurum kimliği taşımaz (yasak 6). Oluşturma olayı teklifle
/// aynı kayıtta olay kaydına yazılır (spec 0007, Req 7).
/// </summary>
public sealed record CreateQuoteCommand(
    Guid CustomerId,
    string Subject,
    string Amount,
    DateOnly? QuoteDate,
    DateOnly? ValidUntil,
    Guid? AssigneeId,
    string? Note
) : IRequest<QuoteResponse>, ISecuredRequest, IQuoteFields
{
    public string[] Roles => [UserRoleNames.Owner, UserRoleNames.Sales];
}

public sealed class CreateQuoteCommandHandler(
    QuoteBusinessRules rules,
    IQuoteRepository quotes,
    IEventLog eventLog,
    TimeProvider timeProvider
) : IRequestHandler<CreateQuoteCommand, QuoteResponse>
{
    public async Task<QuoteResponse> Handle(
        CreateQuoteCommand request,
        CancellationToken cancellationToken
    )
    {
        var (organizationId, userId) = rules.EnsureSession();
        await rules.EnsureCustomerExistsAsync(request.CustomerId, cancellationToken);
        var assigneeId = request.AssigneeId ?? userId;
        await rules.EnsureAssigneeAsync(assigneeId, isBeingAssigned: true, cancellationToken);

        var now = timeProvider.GetUtcNow();
        var content = new QuoteContent(
            request.Subject,
            QuoteAmount.Parse(request.Amount),
            request.QuoteDate ?? OrganizationClock.Today(now),
            request.ValidUntil,
            request.Note
        );

        // Numaranın yılı oluşturma anının kurum takvimindeki yılıdır (teklif tarihinin değil). Olay,
        // eklemeden önce bağlama alınır: teklif ve olay aynı SaveChanges'te yazılır.
        var quote = await quotes.AddWithNextNumberAsync(
            organizationId,
            OrganizationClock.Year(now),
            number =>
            {
                var created = Quote.Create(
                    organizationId,
                    number,
                    request.CustomerId,
                    assigneeId,
                    content,
                    now
                );
                eventLog.Append(EventLogEntry.QuoteCreated(created, userId, now));
                return created;
            },
            cancellationToken
        );
        var view = rules.EnsureFound(await quotes.GetViewAsync(quote.Id, cancellationToken));
        return QuoteResponse.From(view, OrganizationClock.Today(now));
    }
}
