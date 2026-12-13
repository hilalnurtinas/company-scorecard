using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Users;

namespace CompanyScorecard.Domain.UnitTests.Users;

/// <summary>
/// Spec 0024 — kullanıcı ve davet durumları (Req 3–8) ve olaylar (Req 10, AC-7): oturum sürümü rol değişince ve erişim
/// kapanınca artar; davet bağlantısının yalnız özeti saklanır; olaylar e-posta, ad ve bağlantı taşımaz.
/// </summary>
public sealed class UserEventLogTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Org = Guid.CreateVersion7();
    private static readonly Guid Actor = Guid.CreateVersion7();

    private static User NewUser(UserRole role = UserRole.Sales) =>
        User.Create(Org, "Gizem.Yalin@Boreas.Example", "Gizem Yalın", "hash", role, Now);

    [Fact]
    public void ChangeRole_IncrementsSessionVersion_SameRoleNoOp()
    {
        var user = NewUser();
        user.SessionVersion.ShouldBe(1);

        user.ChangeRole(UserRole.Sales).ShouldBeFalse();
        user.SessionVersion.ShouldBe(1);
        user.ChangeRole(UserRole.Finance).ShouldBeTrue();

        user.Role.ShouldBe(UserRole.Finance);
        user.SessionVersion.ShouldBe(2);
    }

    [Fact]
    public void DeactivateReactivate_KeepRole_IncrementSessionVersion()
    {
        var user = NewUser(UserRole.Finance);

        user.Deactivate().ShouldBeTrue();
        user.Deactivate().ShouldBeFalse();
        user.IsActive.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => user.ChangeRole(UserRole.Owner));
        user.Reactivate().ShouldBeTrue();

        user.IsActive.ShouldBeTrue();
        user.Role.ShouldBe(UserRole.Finance);
        user.SessionVersion.ShouldBe(3);
    }

    [Fact]
    public void Invitation_StoresOnlyHash_RenewInvalidatesOldToken_Lifecycle()
    {
        var (invitation, token) = UserInvitation.Create(
            Org,
            " Can.Ozturk@Boreas.Example ",
            " Can Öztürk ",
            UserRole.Sales,
            Actor,
            Now
        );

        token.Length.ShouldBeGreaterThanOrEqualTo(43);
        invitation.TokenHash.ShouldBe(UserInvitation.Hash(token));
        invitation.TokenHash.ShouldNotContain(token);
        invitation.Email.ShouldBe("can.ozturk@boreas.example");
        invitation.FullName.ShouldBe("Can Öztürk");
        invitation.StatusAt(Now).ShouldBe(InvitationStatus.Pending);
        invitation.StatusAt(Now + UserInvitation.Lifetime).ShouldBe(InvitationStatus.Expired);

        var renewed = invitation.Renew(Now.AddDays(6));
        renewed.ShouldNotBe(token);
        invitation.TokenHash.ShouldBe(UserInvitation.Hash(renewed));
        invitation.StatusAt(Now.AddDays(12)).ShouldBe(InvitationStatus.Pending);

        var user = Guid.CreateVersion7();
        invitation.Accept(user, Now.AddDays(7));
        invitation.StatusAt(Now.AddDays(7)).ShouldBe(InvitationStatus.Accepted);
        invitation.AcceptedUserId.ShouldBe(user);
        Should.Throw<InvalidOperationException>(() => invitation.Revoke(Now.AddDays(8)));
        Should.Throw<InvalidOperationException>(() => invitation.Renew(Now.AddDays(8)));
    }

    [Fact]
    public void Invitation_ExpiredOrRevoked_CannotBeAccepted()
    {
        var (expired, _) = UserInvitation.Create(
            Org,
            "a@b.example",
            "A",
            UserRole.Viewer,
            Actor,
            Now
        );
        Should.Throw<InvalidOperationException>(() =>
            expired.Accept(Guid.CreateVersion7(), Now + UserInvitation.Lifetime)
        );

        var (revoked, _) = UserInvitation.Create(
            Org,
            "c@b.example",
            "C",
            UserRole.Viewer,
            Actor,
            Now
        );
        revoked.Revoke(Now.AddHours(1));
        revoked.StatusAt(Now.AddHours(1)).ShouldBe(InvitationStatus.Revoked);
        Should.Throw<InvalidOperationException>(() =>
            revoked.Accept(Guid.CreateVersion7(), Now.AddHours(2))
        );
    }

    [Fact]
    public void Events_CarryIdsAndRoles_NoPersonalData()
    {
        var (invitation, token) = UserInvitation.Create(
            Org,
            "can.ozturk@boreas.example",
            "Can Öztürk",
            UserRole.Sales,
            Actor,
            Now
        );
        var user = NewUser();
        user.ChangeRole(UserRole.Finance);

        EventLogEntry[] entries =
        [
            EventLogEntry.UserInvited(invitation, Actor, Now),
            EventLogEntry.UserInvitationRenewed(invitation, Actor, Now),
            EventLogEntry.UserInvitationRevoked(invitation, Actor, Now),
            EventLogEntry.UserInvitationAccepted(invitation, user, Now),
            EventLogEntry.UserRoleChanged(user, UserRole.Sales, Actor, Now),
            EventLogEntry.UserDeactivated(user, Actor, Now),
            EventLogEntry.UserReactivated(user, Actor, Now),
        ];

        entries
            .Select(e => e.Type)
            .ShouldBe([
                EventLogType.UserInvited,
                EventLogType.UserInvitationRenewed,
                EventLogType.UserInvitationRevoked,
                EventLogType.UserInvitationAccepted,
                EventLogType.UserRoleChanged,
                EventLogType.UserDeactivated,
                EventLogType.UserReactivated,
            ]);
        entries.ShouldAllBe(e =>
            e.OrganizationId == Org && e.Amount == null && e.JobNumber == null
        );
        entries[0].EntityId.ShouldBe(invitation.Id);
        entries[0].ToRole.ShouldBe(UserRole.Sales);
        entries[3].EntityId.ShouldBe(user.Id);
        entries[3].UserId.ShouldBe(user.Id);
        entries[3].RelatedEntityId.ShouldBe(invitation.Id);
        entries[4].FromRole.ShouldBe(UserRole.Sales);
        entries[4].ToRole.ShouldBe(UserRole.Finance);
        // Kişisel veri ve bağlantı için alan yok: hiçbir dize alanı bunları taşımaz.
        foreach (var entry in entries)
        {
            var strings = typeof(EventLogEntry)
                .GetProperties()
                .Where(p => p.PropertyType == typeof(string))
                .Select(p => (string?)p.GetValue(entry) ?? string.Empty);
            strings.ShouldAllBe(v =>
                !v.Contains("boreas", StringComparison.OrdinalIgnoreCase)
                && !v.Contains("Öztürk", StringComparison.Ordinal)
                && !v.Contains(token, StringComparison.Ordinal)
            );
        }
    }
}
