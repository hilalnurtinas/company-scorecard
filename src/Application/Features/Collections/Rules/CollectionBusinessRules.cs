using System.Diagnostics.CodeAnalysis;
using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Jobs;
using NArchitecture.Core.Application.Rules;
using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Features.Collections.Rules;

/// <summary>
/// Collections modülünün kuralları (spec 0012): oturum, bulunamadı (başka kurumun satırı aynı yanıt),
/// tahsil edilmiş satır, sürüm ve tahsilat alanları (Türkçe alan hataları; kural domain'dedir:
/// <see cref="RevenueLine.CheckCollection"/>). Spec 0013: geri almada tahsil edilmemiş satır ve gerekçe
/// mesajları (kural domain'dedir: <see cref="RevenueLine.CheckReason"/>).
/// </summary>
public sealed class CollectionBusinessRules(ITenantContext tenantContext) : BaseBusinessRules
{
    /// <summary>Alan adları (istekteki <c>amount</c>, <c>date</c>, <c>note</c>).</summary>
    public const string AmountField = "Amount";

    public const string DateField = "Date";

    public const string NoteField = "Note";

    public const string AmountNotPositiveMessage = "Tutar 0'dan büyük olmalı.";

    public const string TooManyDecimalsMessage = "Tutar en fazla iki ondalık basamak olabilir.";

    public const string DateInFutureMessage = "Tahsilat tarihi bugünden ileri olamaz.";

    public const string NoteTooLongMessage = "Not en fazla 500 karakter olabilir.";

    /// <summary>Geri alma gerekçesi alanı (istekteki <c>reason</c>; spec 0013 AC-6).</summary>
    public const string ReasonField = "Reason";

    public const string ReasonRequiredMessage = "Geri alma gerekçesini yazın.";

    public const string ReasonTooLongMessage = "Gerekçe en fazla 500 karakter olabilir.";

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

    /// <summary>Satır yok ya da başka kurumun: ikisi aynı yanıttır (varlık sızdırılmaz, Req 16).</summary>
    public T EnsureFound<T>([NotNull] T? entity)
        where T : class => entity ?? throw new NotFoundException("Kayıt bulunamadı.");

    /// <summary>Tahsil edilmiş satıra tahsilat 409 <c>revenue_line.already_collected</c> (AC-10).</summary>
    public void EnsureNotCollected(RevenueLine line)
    {
        if (line.Status == RevenueLineStatus.Collected)
        {
            throw new RevenueLineAlreadyCollectedException();
        }
    }

    /// <summary>
    /// Tahsil edilmemiş (BEKLİYOR ya da GECİKTİ) satırda geri alma 409 <c>revenue_line.not_collected</c>
    /// (spec 0013 AC-7); sürüm denetiminden önce (0012 <see cref="EnsureNotCollected"/> sırası).
    /// </summary>
    public void EnsureCollected(RevenueLine line)
    {
        if (line.Status != RevenueLineStatus.Collected)
        {
            throw new RevenueLineNotCollectedException();
        }
    }

    /// <summary>
    /// Kapalı (TAMAMLANDI ya da İPTAL) işin satırında tahsilat ve önizlemesi 409 <c>revenue_line.job_closed</c> (spec
    /// 0031 Req 9, AC-6); tahsil edilmiş satır ve sürüm denetiminden önce.
    /// </summary>
    public void EnsureJobActiveForCollect(JobStatus jobStatus)
    {
        if (jobStatus != JobStatus.Active)
        {
            throw RevenueLineJobClosedException.OnCollect();
        }
    }

    /// <summary>Kapalı işin satırında tahsilatı geri alma 409 <c>revenue_line.job_closed</c> (spec 0031 Req 9).</summary>
    public void EnsureJobActiveForReverse(JobStatus jobStatus)
    {
        if (jobStatus != JobStatus.Active)
        {
            throw RevenueLineJobClosedException.OnReverse();
        }
    }

    /// <summary>Kullanıcının açtığı sürüm güncel değilse tahsilat reddedilir (Req 13).</summary>
    public void EnsureVersionIsCurrent(RevenueLine line, uint expectedVersion)
    {
        if (line.Version != expectedVersion)
        {
            throw new RevenueLineConcurrencyConflictException();
        }
    }

    /// <summary>
    /// Tahsilat alanları (spec 0012 Req 6; User experience mesajları): kurala uymayan her alan için alan
    /// hatası. Tutarda ikiden fazla ondalık basamak yazılmışsa (<c>1.230</c> dahil) reddedilir. Satır tutarı
    /// ve kazanma tarihi mesajda Türkçe biçimdedir (<c>₺416.666,83</c>, <c>05.11.2026</c>). Spec 0036: teklifsiz işte
    /// (<paramref name="directJob"/>) <paramref name="wonDate"/> sözleşme tarihidir ve alt sınır mesajı onu anar.
    /// </summary>
    public void EnsureCollection(
        RevenueLine line,
        decimal amount,
        DateOnly date,
        string? note,
        DateOnly today,
        DateOnly wonDate,
        bool directJob = false
    )
    {
        var errors = new List<CollectionError>(
            line.CheckCollection(amount, date, note, today, wonDate)
        );
        if (
            amount > 0
            && amount.Scale > RevenueLine.MaxDecimals
            && !errors.Contains(CollectionError.TooManyDecimals)
        )
        {
            errors.Remove(CollectionError.AmountExceedsLine);
            errors.Add(CollectionError.TooManyDecimals);
        }

        if (errors.Count == 0)
        {
            return;
        }

        throw new ValidationException([
            .. errors
                .Select(error =>
                    error switch
                    {
                        CollectionError.AmountNotPositive => (
                            AmountField,
                            AmountNotPositiveMessage
                        ),
                        CollectionError.TooManyDecimals => (AmountField, TooManyDecimalsMessage),
                        CollectionError.AmountExceedsLine => (
                            AmountField,
                            "Tahsil edilen tutar satır tutarını ("
                                + CollectionCodes.Lira(line.Amount)
                                + ") aşamaz."
                        ),
                        CollectionError.DateInFuture => (DateField, DateInFutureMessage),
                        CollectionError.DateBeforeWon => (
                            DateField,
                            (
                                directJob
                                    ? "Tahsilat tarihi işin sözleşme tarihinden ("
                                    : "Tahsilat tarihi işin kazanma tarihinden ("
                            )
                                + CollectionCodes.Date(wonDate)
                                + ") önce olamaz."
                        ),
                        _ => (NoteField, NoteTooLongMessage),
                    }
                )
                .GroupBy(e => e.Item1, StringComparer.Ordinal)
                .Select(g => new ValidationExceptionModel
                {
                    Property = g.Key,
                    Errors = [.. g.Select(e => e.Item2)],
                }),
        ]);
    }
}
