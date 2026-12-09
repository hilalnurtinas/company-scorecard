using System.Diagnostics.CodeAnalysis;
using System.Globalization;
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

    /// <summary>Teklif düzeyindeki alanların adları (istekteki <c>customerId</c>, <c>quoteDate</c>).</summary>
    public const string CustomerField = "CustomerId";

    public const string QuoteDateField = "QuoteDate";

    /// <summary>REVİZYONDA teklif düzeyindeki alan değişikliğinin mesajı (spec 0008 Req 2, plan R6).</summary>
    public const string NotChangeableInRevisionMessage = "Revizyonda değiştirilemez.";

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
    /// Yalnız TASLAK teklif ve REVİZYONDA teklifin taslak sürümü düzenlenir (spec 0007 Req 1; 0006 I-3;
    /// spec 0008 Req 2): gönderilmiş ya da kapatılmış teklifin düzenlemesi 409 <c>quote.not_editable</c>,
    /// teklif değişmez.
    /// </summary>
    public void EnsureEditable(Quote quote)
    {
        if (quote.Status is not (QuoteStatus.Draft or QuoteStatus.Revised))
        {
            throw new QuoteNotEditableException();
        }
    }

    /// <summary>
    /// REVİZYONDA'da teklif düzeyindeki müşteri, sorumlu ve teklif tarihi değişmez (spec 0008 Req 2, plan
    /// R6): kayıtlı değerden farklı olan her alan için alan hatası; aynı değer serbesttir.
    /// </summary>
    public void EnsureQuoteFieldsUnchanged(
        Quote quote,
        Guid customerId,
        Guid assigneeId,
        DateOnly quoteDate
    )
    {
        var changed = new List<string>();
        if (customerId != quote.CustomerId)
        {
            changed.Add(CustomerField);
        }

        if (assigneeId != quote.AssigneeUserId)
        {
            changed.Add(AssigneeField);
        }

        if (quoteDate != quote.CurrentRevision.QuoteDate)
        {
            changed.Add(QuoteDateField);
        }

        if (changed.Count > 0)
        {
            throw new ValidationException([
                .. changed.Select(field => new ValidationExceptionModel
                {
                    Property = field,
                    Errors = [NotChangeableInRevisionMessage],
                }),
            ]);
        }
    }

    /// <summary>
    /// Hedef kodu tanımlı ve geçiş izinli olmalı (Req 4, <see cref="QuoteTransition"/>); tanımsız hedef de
    /// aynı yanıtı alır (plan R4). KAZANILDI bu yolla hedeflenemez: kazanma iş açmadan olmaz, yalnız
    /// kazanma komutuyla (spec 0011 plan R4).
    /// </summary>
    public QuoteStatus EnsureTransitionAllowed(Quote quote, string? target)
    {
        if (
            !QuoteCodes.TryParseStatus(target, out var to)
            || to == QuoteStatus.Won
            || !QuoteTransition.IsAllowed(quote.Status, to)
        )
        {
            throw new QuoteInvalidTransitionException();
        }

        return to;
    }

    /// <summary>
    /// Teklif kazanılabilir olmalı: yalnız GÖNDERİLDİ ya da REVİZYONDA (spec 0011 Req 1); aksi 409
    /// <c>quote.invalid_transition</c>, hiçbir şey yazılmaz.
    /// </summary>
    public void EnsureWinnable(Quote quote)
    {
        if (!QuoteTransition.IsAllowed(quote.Status, QuoteStatus.Won))
        {
            throw new QuoteInvalidTransitionException();
        }
    }

    /// <summary>
    /// Kazanma tarihi (spec 0011 Req 2): bugünden ileri ve geçerli (son gönderilmiş) sürümün gönderim
    /// tarihinden önce olamaz; alan hatası (<c>date</c>). Gönderim tarihi mesajda <c>dd.MM.yyyy</c>
    /// biçimindedir (spec, User experience).
    /// </summary>
    public void EnsureWinDate(Quote quote, DateOnly date, DateOnly today)
    {
        if (quote.CheckTransitionDate(date, today) is not { } error)
        {
            return;
        }

        var message = error switch
        {
            QuoteTransitionDateError.Future => "Kazanma tarihi bugünden ileri olamaz.",
            QuoteTransitionDateError.BeforeSentDate when quote.LastSentDate is { } sentDate =>
                "Kazanma tarihi gönderim tarihinden ("
                    + sentDate.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
                    + ") önce olamaz.",
            _ => "Kazanma tarihi teklif tarihinden önce olamaz.",
        };
        throw new ValidationException([
            new ValidationExceptionModel { Property = DateField, Errors = [message] },
        ]);
    }

    /// <summary>
    /// Gönderim/kapanış tarihi kuralı (Req 1–3): alan hatası (<c>date</c>), mesaj değeri içermez.
    /// Revizyon açmada yalnız "bugünden ileri olamaz" (plan 0008 A-5); revizyon gönderiminde alt sınır
    /// önceki sürümün gönderim tarihidir (spec 0008 Req 3).
    /// </summary>
    public void EnsureTransitionDate(Quote quote, QuoteStatus target, DateOnly date, DateOnly today)
    {
        var check =
            target == QuoteStatus.Revised
                ? Quote.CheckRevisionOpenDate(date, today)
                : quote.CheckTransitionDate(date, today);
        if (check is not { } error)
        {
            return;
        }

        var subject = target switch
        {
            QuoteStatus.Sent => "Gönderim tarihi",
            QuoteStatus.Revised => "Revizyon tarihi",
            _ => "Kapanış tarihi",
        };
        var message = error switch
        {
            QuoteTransitionDateError.Future => $"{subject} bugünden ileri olamaz.",
            QuoteTransitionDateError.BeforeSentDate
                when target == QuoteStatus.Sent && quote.Status == QuoteStatus.Revised =>
                $"{subject} önceki sürümün gönderim tarihinden önce olamaz.",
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
