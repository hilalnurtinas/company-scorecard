using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Targets;
using NArchitecture.Core.Application.Rules;
using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Features.Targets.Rules;

/// <summary>
/// Targets modülünün kuralları (spec 0015): oturum, seçilebilir yıl (geçen, bu, gelecek yıl — kurumun takvimine
/// göre; plan R6), dönem (ay 1–12, çeyrek 1–4), sürüm (iyimser kilit; ilk koymada sürüm yok) ve tutar alanı
/// mesajları (kural domain'dedir: <see cref="TargetAmount"/>).
/// </summary>
public sealed class TargetBusinessRules(ITenantContext tenantContext) : BaseBusinessRules
{
    /// <summary>Alan adı (istekteki <c>amount</c>).</summary>
    public const string AmountField = "Amount";

    public const string AmountInvalidMessage = "Hedef 0'dan büyük, kuruşsuz bir tutar olmalı.";

    public const string AmountTooLargeMessage = "Hedef en fazla ₺999.999.999.999 olabilir.";

    public const string NotFoundMessage = "Kayıt bulunamadı.";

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

    /// <summary>Seçilebilir yıllar: geçen, bu ve gelecek yıl (<paramref name="today"/> kurumun takvimindeki gün).</summary>
    public static IReadOnlyList<int> SelectableYears(DateOnly today) =>
        [today.Year - 1, today.Year, today.Year + 1];

    /// <summary>Seçilebilir yıl dışı okuma ve değişiklik 404 (spec 0015 Req 1, AC-7).</summary>
    public void EnsureSelectableYear(int year, DateOnly today)
    {
        if (!SelectableYears(today).Contains(year))
        {
            throw new NotFoundException(NotFoundMessage);
        }
    }

    /// <summary>Ay 1–12, çeyrek 1–4; aksi 404.</summary>
    public void EnsurePeriod(int year, TargetScope scope, int index)
    {
        if (!Target.IsValidPeriod(year, scope, index))
        {
            throw new NotFoundException(NotFoundMessage);
        }
    }

    /// <summary>
    /// Kullanıcının açtığı hâl güncel değilse değişiklik reddedilir (spec 0015 Req 11): kayıt varken sürüm
    /// eşleşmeli; kayıt yokken sürüm gönderilmemeli; kayıt varken sürüm gönderilmemişse (ilk koyma bu arada
    /// başkası tarafından yapıldı) de çakışmadır.
    /// </summary>
    public void EnsureVersionIsCurrent(Target? target, uint? expectedVersion)
    {
        if (target?.Version != expectedVersion)
        {
            throw new TargetConcurrencyConflictException();
        }
    }

    /// <summary>Kaldırılacak hedef yok (hiç konmamış ya da kaldırılmış): 404.</summary>
    public Target EnsureHasTarget(Target? target) =>
        target is { Amount: not null } ? target : throw new NotFoundException(NotFoundMessage);
}
