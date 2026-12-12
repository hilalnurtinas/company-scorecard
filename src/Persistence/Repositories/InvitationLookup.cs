using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>
/// ADR-0008: kiracı filtresinin İKİNCİ istisnası (ilki ADR-0006, <see cref="UserCredentialLookup"/>). Davet bağlantısı
/// oturumsuz açılır; kurum henüz bilinmez. Yalnız en az alanlar döner; yazma burada yapılmaz (kabul, davetin kurumuna
/// bağlı bağlamla yazar). Bu dosya ve <see cref="UserCredentialLookup"/> dışında <c>IgnoreQueryFilters</c> kullanılamaz
/// (mimari test).
/// </summary>
internal sealed class InvitationLookup(ScorecardDbContext dbContext) : IInvitationLookup
{
    public Task<InvitationCredential?> FindByTokenHashAsync(
        string tokenHash,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .UserInvitations.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(i => i.TokenHash == tokenHash)
            .Join(
                dbContext.Organizations.IgnoreQueryFilters(),
                i => i.OrganizationId,
                o => o.Id,
                (i, o) =>
                    new InvitationCredential(
                        i.Id,
                        i.OrganizationId,
                        o.Name,
                        i.FullName,
                        i.Email,
                        i.Role,
                        i.ExpiresAt,
                        i.AcceptedAt,
                        i.RevokedAt
                    )
            )
            .SingleOrDefaultAsync(cancellationToken);

    public Task<bool> IsEmailPendingAsync(
        string email,
        DateTimeOffset now,
        CancellationToken cancellationToken,
        Guid? exceptInvitationId = null
    ) =>
        dbContext
            .UserInvitations.IgnoreQueryFilters()
            .AnyAsync(
                i =>
                    i.Email == email
                    && i.Id != exceptInvitationId
                    && i.AcceptedAt == null
                    && i.RevokedAt == null
                    && i.ExpiresAt > now,
                cancellationToken
            );
}
