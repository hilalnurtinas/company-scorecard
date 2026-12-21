using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Users;

namespace CompanyScorecard.Infrastructure.UnitTests.Notifications;

/// <summary>Review 0038 I-1: alıcı görünümü yazdırılırsa (log, hata iletisi) e-posta adresi görünmez (KVKK).</summary>
public sealed class WeeklySummaryUserViewTests
{
    [Fact]
    public void ToString_Always_OmitsEmail()
    {
        var userId = Guid.CreateVersion7();
        var view = new WeeklySummaryUserView(userId, "ayse@boreas.example", UserRole.Owner, true);

        var text = view.ToString();

        text.ShouldNotContain("ayse", Case.Insensitive);
        text.ShouldNotContain("@");
        text.ShouldNotContain("boreas", Case.Insensitive);
        text.ShouldContain(userId.ToString());
    }
}
