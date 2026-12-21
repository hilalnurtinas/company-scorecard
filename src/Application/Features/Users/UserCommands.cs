using System.Globalization;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Features.Users.Rules;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Users;
using NArchitecture.Core.Application.Pipelines.Authorization;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Users;

/// <summary>Listedeki satırın durumu (spec 0024 Req 2).</summary>
public enum UserListStatus
{
    Active,
    Pending,
    Expired,
    Inactive,
}

/// <summary>Kullanıcı ya da açık davet satırı. <see cref="IsInvitation"/> davette; <see cref="IsSelf"/> oturumdaki kişi.</summary>
public sealed record UserListItem(
    Guid Id,
    bool IsInvitation,
    string FullName,
    string Email,
    UserRole Role,
    UserListStatus Status,
    DateTimeOffset? ExpiresAt,
    bool IsSelf,
    uint Version
);

/// <summary>Yeni davet ya da yeni bağlantı: bağlantı (token) yalnız bu yanıtta (Req 3, 5).</summary>
public sealed record InvitationLinkResponse(
    Guid InvitationId,
    string Token,
    DateTimeOffset ExpiresAt
);

/// <summary>Kullanıcılar ve açık davetler (Req 2; yalnız Sahip). Sıra: etkinler, davetler, kapalılar; her grupta ada göre.</summary>
public sealed record ListUsersQuery : IRequest<IReadOnlyList<UserListItem>>, ISecuredRequest
{
    public string[] Roles => UserManagers.Roles;
}

public sealed class ListUsersQueryHandler(
    UserBusinessRules rules,
    IUserRepository users,
    TimeProvider timeProvider
) : IRequestHandler<ListUsersQuery, IReadOnlyList<UserListItem>>
{
    private static readonly StringComparer ByName = StringComparer.Create(
        CultureInfo.GetCultureInfo("tr-TR"),
        CompareOptions.IgnoreCase
    );

    public async Task<IReadOnlyList<UserListItem>> Handle(
        ListUsersQuery request,
        CancellationToken cancellationToken
    )
    {
        var (_, userId) = rules.EnsureSession();
        var now = timeProvider.GetUtcNow();
        var items = (await users.ListUsersAsync(cancellationToken))
            .Select(u => new UserListItem(
                u.Id,
                false,
                u.FullName,
                u.Email,
                u.Role,
                u.IsActive ? UserListStatus.Active : UserListStatus.Inactive,
                null,
                u.Id == userId,
                u.Version
            ))
            .Concat(
                (await users.ListOpenInvitationsAsync(cancellationToken)).Select(
                    i => new UserListItem(
                        i.Id,
                        true,
                        i.FullName,
                        i.Email,
                        i.Role,
                        i.StatusAt(now) == InvitationStatus.Expired
                            ? UserListStatus.Expired
                            : UserListStatus.Pending,
                        i.ExpiresAt,
                        false,
                        i.Version
                    )
                )
            );
        return
        [
            .. items
                .OrderBy(i =>
                    i.Status switch
                    {
                        UserListStatus.Active => 0,
                        UserListStatus.Pending or UserListStatus.Expired => 1,
                        _ => 2,
                    }
                )
                .ThenBy(i => i.FullName, ByName),
        ];
    }
}

/// <summary>Kullanıcı davet et (Req 3; yalnız Sahip): ad, e-posta, rol; yanıt bağlantıyı bir kez verir.</summary>
public sealed record InviteUserCommand(string? FullName, string? Email, UserRole Role)
    : IRequest<InvitationLinkResponse>,
        ISecuredRequest
{
    public string[] Roles => UserManagers.Roles;
}

public sealed class InviteUserCommandHandler(
    UserBusinessRules rules,
    IUserRepository users,
    IEventLog eventLog,
    TimeProvider timeProvider
) : IRequestHandler<InviteUserCommand, InvitationLinkResponse>
{
    public async Task<InvitationLinkResponse> Handle(
        InviteUserCommand request,
        CancellationToken cancellationToken
    )
    {
        var (organizationId, userId) = rules.EnsureSession();
        var now = timeProvider.GetUtcNow();
        var (fullName, email) = await rules.EnsureInviteFieldsAsync(
            request.FullName,
            request.Email,
            now,
            cancellationToken
        );
        var (invitation, token) = UserInvitation.Create(
            organizationId,
            email,
            fullName,
            request.Role,
            userId,
            now
        );
        users.Add(invitation);
        eventLog.Append(EventLogEntry.UserInvited(invitation, userId, now));
        await users.SaveAsync(cancellationToken);
        return new InvitationLinkResponse(invitation.Id, token, invitation.ExpiresAt);
    }
}

/// <summary>Yeni bağlantı (Req 5): eskisi geçersizleşir, süre yeniden 7 gün.</summary>
public sealed record RenewInvitationCommand(Guid Id, uint Version)
    : IRequest<InvitationLinkResponse>,
        ISecuredRequest
{
    public string[] Roles => UserManagers.Roles;
}

public sealed class RenewInvitationCommandHandler(
    UserBusinessRules rules,
    IUserRepository users,
    IEventLog eventLog,
    TimeProvider timeProvider
) : IRequestHandler<RenewInvitationCommand, InvitationLinkResponse>
{
    public async Task<InvitationLinkResponse> Handle(
        RenewInvitationCommand request,
        CancellationToken cancellationToken
    )
    {
        var (_, userId) = rules.EnsureSession();
        var now = timeProvider.GetUtcNow();
        var invitation = await OpenInvitationAsync(users, request.Id, cancellationToken);
        await rules.EnsureEmailStillAvailableAsync(invitation, now, cancellationToken);
        var token = invitation.Renew(now);
        eventLog.Append(EventLogEntry.UserInvitationRenewed(invitation, userId, now));
        await users.SaveAsync(cancellationToken, (invitation, request.Version));
        return new InvitationLinkResponse(invitation.Id, token, invitation.ExpiresAt);
    }

    internal static async Task<UserInvitation> OpenInvitationAsync(
        IUserRepository users,
        Guid id,
        CancellationToken cancellationToken
    )
    {
        var invitation = await users.FindInvitationAsync(id, cancellationToken)
            ?? throw UserBusinessRules.NotFound();
        // Kabul edilmiş ya da geri alınmış davet listede yoktur: değiştirmek isteyen eski bir görünümdür.
        if (invitation.AcceptedAt is not null || invitation.RevokedAt is not null)
        {
            throw Common.Errors.UserConflictException.Concurrency();
        }

        return invitation;
    }
}

/// <summary>Daveti geri al (Req 5).</summary>
public sealed record RevokeInvitationCommand(Guid Id, uint Version) : IRequest, ISecuredRequest
{
    public string[] Roles => UserManagers.Roles;
}

public sealed class RevokeInvitationCommandHandler(
    UserBusinessRules rules,
    IUserRepository users,
    IEventLog eventLog,
    TimeProvider timeProvider
) : IRequestHandler<RevokeInvitationCommand>
{
    public async Task Handle(RevokeInvitationCommand request, CancellationToken cancellationToken)
    {
        var (_, userId) = rules.EnsureSession();
        var now = timeProvider.GetUtcNow();
        var invitation = await RenewInvitationCommandHandler.OpenInvitationAsync(
            users,
            request.Id,
            cancellationToken
        );
        invitation.Revoke(now);
        eventLog.Append(EventLogEntry.UserInvitationRevoked(invitation, userId, now));
        await users.SaveAsync(cancellationToken, (invitation, request.Version));
    }
}

/// <summary>Rol değiştir (Req 6, 9): kendini değiştirme ve son sahip korumalı; oturum sürümü artar.</summary>
public sealed record ChangeUserRoleCommand(Guid Id, UserRole Role, uint Version)
    : IRequest,
        ISecuredRequest
{
    public string[] Roles => UserManagers.Roles;
}

public sealed class ChangeUserRoleCommandHandler(
    UserBusinessRules rules,
    IUserRepository users,
    IEventLog eventLog,
    IChainTransaction transaction,
    TimeProvider timeProvider
) : IRequestHandler<ChangeUserRoleCommand>
{
    public async Task Handle(ChangeUserRoleCommand request, CancellationToken cancellationToken)
    {
        var (_, userId) = rules.EnsureSession();
        var now = timeProvider.GetUtcNow();
        var target = await users.FindUserAsync(request.Id, cancellationToken)
            ?? throw UserBusinessRules.NotFound();
        UserBusinessRules.EnsureNotSelf(target, userId);
        if (!target.IsActive)
        {
            throw Common.Errors.UserConflictException.Concurrency();
        }

        var from = target.Role;
        if (from == request.Role)
        {
            // Değişiklik yok, yazılacak bir şey de yok; eski görünümden gelen istek yine çakışma alır (review 0024 I-1).
            if (target.Version != request.Version)
            {
                throw Common.Errors.UserConflictException.Concurrency();
            }

            return;
        }

        var losesOwner = from == UserRole.Owner;
        var owners = losesOwner
            ? await GuardOwnersAsync(users, target, cancellationToken)
            : (Organization?)null;
        target.ChangeRole(request.Role);
        eventLog.Append(EventLogEntry.UserRoleChanged(target, from, userId, now));
        await SaveRevokingSessionsAsync(
            users,
            transaction,
            owners,
            now,
            cancellationToken,
            (target, request.Version)
        );
    }

    /// <summary>
    /// Spec 0039 Req 6: rol değişikliği ve erişim kapatma, kullanıcının bütün açık oturum zincirlerini AYNI işlemde
    /// iptal eder; kayıt düşerse (çakışma) iptal de geri alınır.
    /// </summary>
    internal static Task SaveRevokingSessionsAsync(
        IUserRepository users,
        IChainTransaction transaction,
        Organization? owners,
        DateTimeOffset now,
        CancellationToken cancellationToken,
        (User Entity, uint Version) target
    ) =>
        transaction.ExecuteAsync(
            async ct =>
            {
                await users.RevokeRefreshSessionsAsync(target.Entity.Id, now, ct);
                await SaveWithOwnersAsync(users, owners, ct, target);
                return true;
            },
            cancellationToken
        );

    /// <summary>
    /// Bir sahip düşecekse önce kurum satırı (bekçi) okunur ve sürümü yakalanır, SONRA etkin sahipler sayılır
    /// (review 0024 H-1). Sayımdan önce commit olan bir düşürme sayımda görünür (son sahip); sayımdan sonra commit
    /// olan kurum sürümünü değiştirir ve bu istek kaydederken çakışma alır. Sıra tersse arada commit olan yarış
    /// hiçbir denetimde görünmez.
    /// </summary>
    internal static async Task<Organization> GuardOwnersAsync(
        IUserRepository users,
        User target,
        CancellationToken cancellationToken
    )
    {
        var organization = await users.GetOrganizationAsync(cancellationToken);
        await UserBusinessRules.EnsureAnotherOwnerAsync(users, target, cancellationToken);
        return organization;
    }

    /// <summary>
    /// <paramref name="owners"/> varsa (bir sahip düşüyor) kurumun sahip sürümü de değişir ve kurum satırı, okunduğu
    /// sürümle kaydedilir: aynı anda iki sahibi düşüren iki istekten ikincisi bu satırın kilidine takılır (plan R3).
    /// </summary>
    internal static async Task SaveWithOwnersAsync(
        IUserRepository users,
        Organization? owners,
        CancellationToken cancellationToken,
        (object Entity, uint Version) target
    )
    {
        if (owners is null)
        {
            await users.SaveAsync(cancellationToken, target);
            return;
        }

        var organizationVersion = owners.Version;
        owners.TouchOwners();
        await users.SaveAsync(cancellationToken, target, (owners, organizationVersion));
    }
}

/// <summary>Erişimi kapat (Req 7, 9): kendini kapatma ve son sahip korumalı; oturum sürümü artar.</summary>
public sealed record DeactivateUserCommand(Guid Id, uint Version) : IRequest, ISecuredRequest
{
    public string[] Roles => UserManagers.Roles;
}

public sealed class DeactivateUserCommandHandler(
    UserBusinessRules rules,
    IUserRepository users,
    IEventLog eventLog,
    IChainTransaction transaction,
    TimeProvider timeProvider
) : IRequestHandler<DeactivateUserCommand>
{
    public async Task Handle(DeactivateUserCommand request, CancellationToken cancellationToken)
    {
        var (_, userId) = rules.EnsureSession();
        var now = timeProvider.GetUtcNow();
        var target = await users.FindUserAsync(request.Id, cancellationToken)
            ?? throw UserBusinessRules.NotFound();
        UserBusinessRules.EnsureNotSelf(target, userId);
        if (!target.IsActive)
        {
            throw Common.Errors.UserConflictException.Concurrency();
        }

        var owners =
            target.Role == UserRole.Owner
                ? await ChangeUserRoleCommandHandler.GuardOwnersAsync(
                    users,
                    target,
                    cancellationToken
                )
                : null;
        target.Deactivate();
        eventLog.Append(EventLogEntry.UserDeactivated(target, userId, now));
        await ChangeUserRoleCommandHandler.SaveRevokingSessionsAsync(
            users,
            transaction,
            owners,
            now,
            cancellationToken,
            (target, request.Version)
        );
    }
}

/// <summary>Erişimi aç (Req 7): önceki rolüyle.</summary>
public sealed record ReactivateUserCommand(Guid Id, uint Version) : IRequest, ISecuredRequest
{
    public string[] Roles => UserManagers.Roles;
}

public sealed class ReactivateUserCommandHandler(
    UserBusinessRules rules,
    IUserRepository users,
    IEventLog eventLog,
    TimeProvider timeProvider
) : IRequestHandler<ReactivateUserCommand>
{
    public async Task Handle(ReactivateUserCommand request, CancellationToken cancellationToken)
    {
        var (_, userId) = rules.EnsureSession();
        var now = timeProvider.GetUtcNow();
        var target = await users.FindUserAsync(request.Id, cancellationToken)
            ?? throw UserBusinessRules.NotFound();
        UserBusinessRules.EnsureNotSelf(target, userId);
        if (!target.Reactivate())
        {
            throw Common.Errors.UserConflictException.Concurrency();
        }

        eventLog.Append(EventLogEntry.UserReactivated(target, userId, now));
        await users.SaveAsync(cancellationToken, (target, request.Version));
    }
}
