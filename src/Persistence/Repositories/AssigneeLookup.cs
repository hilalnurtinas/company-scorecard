using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>
/// Teklif sorumlusu adayları; kiracı filtresinden geçer (başka kurumun kullanıcısı görünmez). E-posta
/// projeksiyona alınmaz (KVKK).
/// </summary>
internal sealed class AssigneeLookup(ScorecardDbContext dbContext) : IAssigneeLookup
{
    private const string TurkishCollation = "tr-x-icu";

    public Task<AssigneeCandidate?> FindAsync(Guid userId, CancellationToken cancellationToken) =>
        dbContext
            .Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new AssigneeCandidate(u.Id, u.FullName, u.Role, u.IsActive))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<AssigneeCandidate>> ListEligibleAsync(
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .Users.AsNoTracking()
            .Where(u => u.IsActive && (u.Role == UserRole.Owner || u.Role == UserRole.Sales))
            .OrderBy(u => EF.Functions.Collate(u.FullName, TurkishCollation))
            .ThenBy(u => u.Id)
            .Select(u => new AssigneeCandidate(u.Id, u.FullName, u.Role))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<string, AssigneeCandidate>> ListEligibleByEmailAsync(
        CancellationToken cancellationToken
    ) =>
        (
            await dbContext
                .Users.AsNoTracking()
                .Where(u => u.IsActive && (u.Role == UserRole.Owner || u.Role == UserRole.Sales))
                .Select(u => new
                {
                    u.Email,
                    Candidate = new AssigneeCandidate(u.Id, u.FullName, u.Role),
                })
                .ToListAsync(cancellationToken)
        ).ToDictionary(u => User.NormalizeEmail(u.Email), u => u.Candidate, StringComparer.Ordinal);
}
