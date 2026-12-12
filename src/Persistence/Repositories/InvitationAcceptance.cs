using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>
/// ADR-0008: kabul yazımı filtre atlamaz. Kurum, <see cref="InvitationLookup"/> ile bağlantıdan bulunur; yazım o kuruma
/// bağlı ayrı bir bağlamla yapılır (geliştirme tohumunun deseni). Davet yeniden okunur (bekleyen mi), kullanıcı ve
/// kabul olayı tek kayıtta yazılır; eşzamanlı ikinci kabul davetin iyimser kilidine ya da e-postanın tekil indeksine
/// takılır.
/// </summary>
internal sealed class InvitationAcceptance(DbContextOptions<ScorecardDbContext> options)
    : IInvitationAcceptance
{
    public async Task<UserCredential> AcceptAsync(
        Guid invitationId,
        Guid organizationId,
        string passwordHash,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        await using var db = new ScorecardDbContext(
            options,
            new OrganizationTenant(organizationId)
        );
        var invitation = await db.UserInvitations.SingleOrDefaultAsync(
            i => i.Id == invitationId,
            cancellationToken
        ) ?? throw UserConflictException.InvitationInvalid();
        if (invitation.StatusAt(now) != InvitationStatus.Pending)
        {
            throw UserConflictException.InvitationInvalid();
        }

        var user = User.Create(
            organizationId,
            invitation.Email,
            invitation.FullName,
            passwordHash,
            invitation.Role,
            now
        );
        db.Users.Add(user);
        invitation.Accept(user.Id, now);
        db.EventLog.Add(EventLogEntry.UserInvitationAccepted(invitation, user, now));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw UserConflictException.InvitationInvalid();
        }
        catch (DbUpdateException exception)
            when (exception.InnerException
                    is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }
            )
        {
            throw UserConflictException.InvitationInvalid();
        }

        return new UserCredential(
            user.Id,
            organizationId,
            passwordHash,
            user.Role,
            user.FullName,
            user.IsActive,
            user.SessionVersion
        );
    }

    /// <summary>Yalnız davetin kurumunun kiracı bağlamı.</summary>
    private sealed record OrganizationTenant(Guid? OrganizationId) : ITenantContext
    {
        public Guid? UserId => null;
    }
}
