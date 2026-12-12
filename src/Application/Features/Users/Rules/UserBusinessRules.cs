using System.Net.Mail;
using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Rules;
using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;

namespace CompanyScorecard.Application.Features.Users.Rules;

/// <summary>Kullanıcı yönetimini yapan rol (spec 0024 Req 1): yalnız Sahip.</summary>
public static class UserManagers
{
    public static readonly string[] Roles = [UserRoleNames.Owner];
}

/// <summary>
/// Kullanıcı yönetiminin kuralları (spec 0024): oturum, ad ve e-posta, sistem geneli e-posta tekliği (ADR-0006,
/// ADR-0008), kendini değiştirme ve son sahip. İletiler değeri tekrar etmez (KVKK).
/// </summary>
public sealed class UserBusinessRules(
    ITenantContext tenantContext,
    IUserCredentialLookup credentials,
    IInvitationLookup invitations
) : BaseBusinessRules
{
    public const string FullNameField = "FullName";
    public const string EmailField = "Email";
    public const string FullNameMessage = "Ad 1–200 karakter olmalı.";
    public const string EmailInvalidMessage = "Geçerli bir e-posta yazın.";
    public const string EmailUnavailableMessage = "Bu e-posta kullanılamıyor.";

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

    /// <summary>Ad ve e-posta biçimi; e-posta sistemde bir kullanıcıya ya da bekleyen bir davete aitse alan hatası.</summary>
    public async Task<(string FullName, string Email)> EnsureInviteFieldsAsync(
        string? fullName,
        string? email,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var errors = new List<ValidationExceptionModel>();
        var name = fullName?.Trim() ?? string.Empty;
        if (name.Length is 0 or > User.FullNameMaxLength)
        {
            errors.Add(Field(FullNameField, FullNameMessage));
        }

        var normalized = IsEmail(email) ? User.NormalizeEmail(email!) : null;
        if (normalized is null)
        {
            errors.Add(Field(EmailField, EmailInvalidMessage));
        }
        else if (
            await credentials.FindByEmailAsync(normalized, cancellationToken) is not null
            || await invitations.IsEmailPendingAsync(normalized, now, cancellationToken)
        )
        {
            errors.Add(Field(EmailField, EmailUnavailableMessage));
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        return (name, normalized!);
    }

    /// <summary>
    /// Yeni bağlantı (Req 5) davetin e-postasını yeniden denetler (review 0024 L-2): süresi dolmuş davet yenilenirken
    /// e-posta bu arada bir kullanıcıya ya da başka bir bekleyen davete geçmiş olabilir. Davetin kendisi sayılmaz.
    /// </summary>
    public async Task EnsureEmailStillAvailableAsync(
        UserInvitation invitation,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        if (
            await credentials.FindByEmailAsync(invitation.Email, cancellationToken) is not null
            || await invitations.IsEmailPendingAsync(
                invitation.Email,
                now,
                cancellationToken,
                invitation.Id
            )
        )
        {
            throw new ValidationException([Field(EmailField, EmailUnavailableMessage)]);
        }
    }

    /// <summary>Sahip kendi rolünü ya da erişimini değiştiremez (Req 9).</summary>
    public static void EnsureNotSelf(User target, Guid userId)
    {
        if (target.Id == userId)
        {
            throw UserConflictException.SelfChange();
        }
    }

    /// <summary>
    /// Etkin bir sahibi düşürmek ya da kapatmak en az bir başka etkin sahip ister (Req 9). Eşzamanlı yarış, kurumun
    /// sahip sürümüyle yakalanır (plan R3).
    /// </summary>
    public static async Task EnsureAnotherOwnerAsync(
        IUserRepository users,
        User target,
        CancellationToken cancellationToken
    )
    {
        if (
            target is { IsActive: true, Role: UserRole.Owner }
            && await users.CountActiveOwnersAsync(cancellationToken) <= 1
        )
        {
            throw UserConflictException.LastOwner();
        }
    }

    public static NotFoundException NotFound() => new("Kayıt bulunamadı.");

    private static bool IsEmail(string? email)
    {
        var trimmed = email?.Trim();
        if (
            string.IsNullOrEmpty(trimmed)
            || trimmed.Length > User.EmailMaxLength
            || trimmed.Any(char.IsWhiteSpace)
        )
        {
            return false;
        }

        return MailAddress.TryCreate(trimmed, out var address)
            && string.Equals(address.Address, trimmed, StringComparison.Ordinal)
            && address.Host.Contains('.', StringComparison.Ordinal);
    }

    private static ValidationExceptionModel Field(string property, string message) =>
        new() { Property = property, Errors = [message] };
}
