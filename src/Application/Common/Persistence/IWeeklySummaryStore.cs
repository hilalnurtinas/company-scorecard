using CompanyScorecard.Domain.Notifications;
using CompanyScorecard.Domain.Users;

namespace CompanyScorecard.Application.Common.Persistence;

/// <summary>
/// Haftalık özetin (spec 0038) tercih ve gönderim kaydı erişimi. Kiracı bağlamlı metotlar yalnız oturumun ya da sistem
/// kapsamının kurumunu görür (filtre atlanmaz). Kapatma bağlantısı metotları (<c>…ForLinkAsync</c>) oturumsuzdur: kurum
/// yalnız doğrulanmış bağlantıdan gelir ve okuma/yazma o kuruma bağlı ayrı bir bağlamla, kiracı filtresi altında yapılır
/// (spec 0029 deseni, plan R7). Adres yalnız okunur; hiçbir kayıtta tutulmaz (KVKK).
/// </summary>
public interface IWeeklySummaryStore
{
    /// <summary>Kullanıcının adresi, rolü ve açıkça seçtiği tercih (yoksa <c>null</c>); kullanıcı yoksa <c>null</c>.</summary>
    Task<WeeklySummaryUserView?> GetUserAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Kullanıcının tercihini yazar (yoksa ekler).</summary>
    Task SetPreferenceAsync(
        Guid userId,
        bool enabled,
        DateTimeOffset now,
        CancellationToken cancellationToken
    );

    /// <summary>Kurumun etkin (erişimi açık) kullanıcıları, açıkça seçtikleri tercihle.</summary>
    Task<IReadOnlyList<WeeklySummaryUserView>> ListActiveUsersAsync(
        CancellationToken cancellationToken
    );

    /// <summary>Haftanın gönderim kayıtları (izlenir: yeniden deneme bu kayıtlar üzerinden yazılır).</summary>
    Task<IReadOnlyList<WeeklySummaryDispatch>> ListDispatchesAsync(
        DateOnly weekStart,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// İlk denemenin kaydını ekler; (kurum, hafta, kullanıcı) zaten varsa (başka süreç almış) hiçbir şey yazmaz ve
    /// <c>false</c> döner.
    /// </summary>
    Task<bool> TryAddDispatchAsync(
        WeeklySummaryDispatch dispatch,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// İzlenen kaydın değişikliğini (yeniden deneme, sonuç) yazar; arada başka süreç yazdıysa (iyimser kilit) hiçbir şey
    /// yazmaz ve <c>false</c> döner.
    /// </summary>
    Task<bool> TrySaveDispatchAsync(
        WeeklySummaryDispatch dispatch,
        CancellationToken cancellationToken
    );

    /// <summary>Kapatma sayfası (salt okunur): bağlantının kurumunun adı ve kullanıcının adresi; yoksa <c>null</c>.</summary>
    Task<WeeklySummaryLinkTarget?> FindForLinkAsync(
        Guid organizationId,
        Guid userId,
        CancellationToken cancellationToken
    );

    /// <summary>Bağlantının kullanıcısının özetini kapatır; kullanıcı yoksa <c>false</c>. Zaten kapalıysa da <c>true</c>.</summary>
    Task<bool> DisableForLinkAsync(
        Guid organizationId,
        Guid userId,
        DateTimeOffset now,
        CancellationToken cancellationToken
    );
}

/// <summary>Kullanıcı (izlenmez): adres yalnız gönderimde ve kendi tercih ekranında kullanılır.</summary>
public sealed record WeeklySummaryUserView(
    Guid UserId,
    string Email,
    UserRole Role,
    bool? Preference
)
{
    /// <summary>Etkin tercih: açıkça seçilmişse o, değilse rol varsayılanı.</summary>
    public bool Enabled => WeeklySummaryPreference.IsEnabled(Preference, Role);

    /// <summary>Kayıt yazdırılırsa (log, hata iletisi) adres görünmez (KVKK; <c>EmailMessage</c> gibi).</summary>
    public override string ToString() =>
        $"{nameof(WeeklySummaryUserView)} {{ UserId = {UserId}, Role = {Role}, Preference = {Preference} }}";
}

/// <summary>Kapatma sayfasının okuması.</summary>
public sealed record WeeklySummaryLinkTarget(string OrganizationName, string Email);
