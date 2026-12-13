namespace CompanyScorecard.Application.Common.Persistence;

/// <summary>
/// Davet kabulünün yazımı (spec 0024 Req 4; ADR-0008): davetin kurumuna bağlı ayrı bir bağlamla, kiracı filtresi
/// altında. Davet hâlâ bekliyorsa kullanıcı davetteki ad, e-posta ve rolle oluşur, davet kabul edilir ve olay yazılır
/// (tek kayıt). Davet bekleyen durumda değilse ya da e-posta bu arada kullanıldıysa
/// <c>UserConflictException.InvitationInvalid</c>.
/// </summary>
public interface IInvitationAcceptance
{
    Task<UserCredential> AcceptAsync(
        Guid invitationId,
        Guid organizationId,
        string passwordHash,
        DateTimeOffset now,
        CancellationToken cancellationToken
    );
}
