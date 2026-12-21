using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Security;
using NArchitecture.Core.Application.Rules;
using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Features.Notifications.Rules;

/// <summary>
/// Notifications modülünün kuralları (spec 0038): tercih uçları kurum ve kullanıcıyı yalnız oturumdan alır (Req 13,
/// yasak 6); kapatma bağlantısının her geçersizliği aynı "bulunamadı" yanıtıdır (hangisi olduğu söylenmez, Req 11).
/// </summary>
public sealed class NotificationBusinessRules(ITenantContext tenantContext) : BaseBusinessRules
{
    /// <summary>Kapatma bağlantısının üst sınırı (98 karakterlik base64url); daha uzunu doğrulanmaz.</summary>
    public const int TokenMaxLength = 256;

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

    /// <summary>Geçersiz, değiştirilmiş, başka kullanıcıya ait ya da süresi dolmuş bağlantı için tek yanıt.</summary>
    public static NotFoundException LinkNotFound() => new("Kayıt bulunamadı.");
}
