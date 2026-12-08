using System.Diagnostics.CodeAnalysis;
using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Quotes;
using NArchitecture.Core.Application.Rules;
using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Features.Quotes.Rules;

public sealed class QuoteBusinessRules(
    ITenantContext tenantContext,
    ICustomerRepository customers,
    IAssigneeLookup assignees
) : BaseBusinessRules
{
    /// <summary>Sorumlu alanının adı (istekteki <c>assigneeId</c>).</summary>
    public const string AssigneeField = "AssigneeId";

    /// <summary>Geçiş tarihinin alan adı (istekteki <c>date</c>).</summary>
    public const string DateField = "Date";

    public const string AssigneeRoleMessage =
        "Sorumlu, Sahip ya da Satış rolünde bir kullanıcı olmalı.";

    /// <summary>Kurum ve kullanıcı yalnız oturumdan gelir (yasak 6); oturum yoksa 401.</summary>
    public (Guid OrganizationId, Guid UserId) EnsureSession()
    {
        if (
            tenantContext.OrganizationId is not { } organizationId
            || tenantContext.UserId is not { } userId
        )
        {
            throw new UnauthenticatedException();
        }

        return (organizationId, userId);
    }

    /// <summary>Teklif yok ya da başka kurumun: ikisi aynı yanıttır (varlık sızdırılmaz, Req 10).</summary>
    public T EnsureFound<T>([NotNull] T? entity)
        where T : class => entity ?? throw NotFound();

    /// <summary>
    /// Müşteri oturumdaki kurumun kartı olmalı; yoksa ya da başka kurumunsa "bulunamadı" (Req 10, plan
    /// R5) — alan hatası değil, her bulunamadı yanıtıyla aynı gövde.
    /// </summary>
    public async Task EnsureCustomerExistsAsync(
        Guid customerId,
        CancellationToken cancellationToken
    )
    {
        if (await customers.GetAsync(customerId, cancellationToken) is null)
        {
            throw NotFound();
        }
    }

    /// <summary>
    /// Sorumlu oturumdaki kurumun kullanıcısı olmalı (yoksa "bulunamadı"). Rol kuralı (Sahip ya da Satış)
    /// yalnız sorumlu atanırken ya da değiştirilirken uygulanır (Req 1): kayıtlı sorumlu korunarak teklif
    /// düzenlenebilir.
    /// </summary>
    public async Task EnsureAssigneeAsync(
        Guid assigneeId,
        bool isBeingAssigned,
        CancellationToken cancellationToken
    )
    {
        var assignee = await assignees.FindAsync(assigneeId, cancellationToken) ?? throw NotFound();
        if (isBeingAssigned && !assignee.IsEligible)
        {
            throw new ValidationException([
                new ValidationExceptionModel
                {
                    Property = AssigneeField,
                    Errors = [AssigneeRoleMessage],
                },
            ]);
        }
    }

    /// <summary>
    /// Yalnız TASLAK teklif düzenlenir (spec 0007 Req 1; 0006 I-3): gönderilmiş ya da kapatılmış teklifin
    /// düzenlemesi 409 <c>quote.not_editable</c>, teklif değişmez.
    /// </summary>
    public void EnsureEditable(Quote quote)
    {
        if (quote.Status != QuoteStatus.Draft)
        {
            throw new QuoteNotEditableException();
        }
    }

    /// <summary>
    /// Hedef kodu tanımlı ve geçiş izinli olmalı (Req 4, <see cref="QuoteTransition"/>); tanımsız hedef de
    /// aynı yanıtı alır (plan R4).
    /// </summary>
    public QuoteStatus EnsureTransitionAllowed(Quote quote, string? target)
    {
        if (
            !QuoteCodes.TryParseStatus(target, out var to)
            || !QuoteTransition.IsAllowed(quote.Status, to)
        )
        {
            throw new QuoteInvalidTransitionException();
        }

        return to;
    }

    /// <summary>
    /// Gönderim/kapanış tarihi kuralı (Req 1–3): alan hatası (<c>date</c>), mesaj değeri içermez.
    /// </summary>
    public void EnsureTransitionDate(Quote quote, QuoteStatus target, DateOnly date, DateOnly today)
    {
        if (quote.CheckTransitionDate(date, today) is not { } error)
        {
            return;
        }

        var subject = target == QuoteStatus.Sent ? "Gönderim tarihi" : "Kapanış tarihi";
        var message = error switch
        {
            QuoteTransitionDateError.Future => $"{subject} bugünden ileri olamaz.",
            QuoteTransitionDateError.BeforeSentDate =>
                $"{subject} gönderim tarihinden önce olamaz.",
            _ => $"{subject} teklif tarihinden önce olamaz.",
        };
        throw new ValidationException([
            new ValidationExceptionModel { Property = DateField, Errors = [message] },
        ]);
    }

    /// <summary>Kullanıcının açtığı sürüm güncel değilse kayıt reddedilir (Req 4).</summary>
    public void EnsureVersionIsCurrent(Quote quote, uint expectedVersion)
    {
        if (quote.Version != expectedVersion)
        {
            throw new QuoteConcurrencyConflictException();
        }
    }

    private static NotFoundException NotFound() => new("Kayıt bulunamadı.");
}
