using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Application.Features.Auth.Commands.Login;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.CrossCuttingConcerns.Exception.Types;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Invitations;

/// <summary>Davet sayfasının gösterdiği bilgi (spec 0024 Req 4): kurum, ad, e-posta.</summary>
public sealed record InvitationInfo(string OrganizationName, string FullName, string Email);

/// <summary>
/// Davet sayfası (Req 4; anonim): bağlantının özetiyle bekleyen davet. Geçersiz bağlantı (yok, süresi dolmuş, geri
/// alınmış, kullanılmış) tek ileti alır — hangisi olduğu söylenmez.
/// </summary>
public sealed record GetInvitationQuery(string? Token) : IRequest<InvitationInfo>;

public sealed class GetInvitationQueryHandler(
    IInvitationLookup invitations,
    TimeProvider timeProvider
) : IRequestHandler<GetInvitationQuery, InvitationInfo>
{
    public async Task<InvitationInfo> Handle(
        GetInvitationQuery request,
        CancellationToken cancellationToken
    )
    {
        var invitation = await InvitationTokens.FindPendingAsync(
            invitations,
            request.Token,
            timeProvider.GetUtcNow(),
            cancellationToken
        );
        return new InvitationInfo(
            invitation.OrganizationName,
            invitation.FullName,
            invitation.Email
        );
    }
}

/// <summary>
/// Daveti kabul et (Req 4; anonim): parola 12–128 karakter ve tekrarıyla aynı; kullanıcı davetteki rolle oluşur ve
/// giriş yapmış olarak döner. Parola loglanmaz.
/// </summary>
public sealed record AcceptInvitationCommand(
    string? Token,
    string? Password,
    string? PasswordConfirmation
) : IRequest<LoginResponse>;

public sealed class AcceptInvitationCommandHandler(
    IInvitationLookup invitations,
    IInvitationAcceptance acceptance,
    IPasswordHashService passwordHashService,
    IAccessTokenService accessTokenService,
    TimeProvider timeProvider
) : IRequestHandler<AcceptInvitationCommand, LoginResponse>
{
    public const int PasswordMinLength = 12;
    public const int PasswordMaxLength = 128;
    public const string PasswordField = "Password";
    public const string PasswordConfirmationField = "PasswordConfirmation";
    public const string PasswordLengthMessage = "Parola en az 12, en çok 128 karakter olmalı.";
    public const string PasswordMismatchMessage = "Parolalar eşleşmiyor.";

    public async Task<LoginResponse> Handle(
        AcceptInvitationCommand request,
        CancellationToken cancellationToken
    )
    {
        var now = timeProvider.GetUtcNow();
        var invitation = await InvitationTokens.FindPendingAsync(
            invitations,
            request.Token,
            now,
            cancellationToken
        );
        var password = request.Password ?? string.Empty;
        var errors = new List<ValidationExceptionModel>();
        if (password.Length is < PasswordMinLength or > PasswordMaxLength)
        {
            errors.Add(new() { Property = PasswordField, Errors = [PasswordLengthMessage] });
        }
        else if (!string.Equals(password, request.PasswordConfirmation, StringComparison.Ordinal))
        {
            errors.Add(
                new() { Property = PasswordConfirmationField, Errors = [PasswordMismatchMessage] }
            );
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        var user = await acceptance.AcceptAsync(
            invitation.Id,
            invitation.OrganizationId,
            passwordHashService.Hash(password),
            now,
            cancellationToken
        );
        var token = accessTokenService.Create(user);
        return new LoginResponse(token.Token, token.ExpiresAt);
    }
}

internal static class InvitationTokens
{
    /// <summary>Bağlantı biçimi: base64url, 43 karakter (32 bayt); başka biçim aranmaz.</summary>
    private const int MaxTokenLength = 64;

    public static async Task<InvitationCredential> FindPendingAsync(
        IInvitationLookup invitations,
        string? token,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > MaxTokenLength)
        {
            throw UserConflictException.InvitationInvalid();
        }

        var invitation = await invitations.FindByTokenHashAsync(
            UserInvitation.Hash(token),
            cancellationToken
        );
        return invitation is not null && invitation.IsPendingAt(now)
            ? invitation
            : throw UserConflictException.InvitationInvalid();
    }
}
