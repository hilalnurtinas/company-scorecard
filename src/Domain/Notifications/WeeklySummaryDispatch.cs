using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Notifications;

/// <summary>Gönderim kaydının durumu (spec 0038 Req 12).</summary>
public enum WeeklySummaryDispatchStatus
{
    /// <summary>Bir süreç almış, gönderiyor.</summary>
    Sending = 1,

    /// <summary>Gönderildi: o hafta o kişiye başka e-posta gitmez.</summary>
    Sent = 2,

    /// <summary>Son deneme başarısız; pencere ve deneme hakkı varsa saat başı yeniden denenir.</summary>
    Failed = 3,
}

/// <summary>
/// Haftalık özetin (kurum, hafta pazartesisi, alıcı) başına tek gönderim kaydı (spec 0038 Req 12, plan R2). Kayıt
/// göndermeden ÖNCE <see cref="WeeklySummaryDispatchStatus.Sending"/> olarak eklenir; benzersiz anahtar ikinci bir
/// sürecin aynı kişiye ikinci e-posta göndermesini engeller. Başarısız gönderim en az bir saat arayla en çok
/// <see cref="MaxAttempts"/> kez denenir; <see cref="WeeklySummaryDispatchStatus.Sending"/>'de kalan kayıt (süreç
/// öldü) <see cref="StaleSendingAfter"/> sonra yeniden alınabilir. E-posta adresi, ad ve içerik TUTMAZ (KVKK): yalnız
/// kurum, hafta, kullanıcı kimliği, deneme sayısı, durum ve zamanlar.
/// </summary>
public sealed class WeeklySummaryDispatch : ITenantOwned
{
    /// <summary>Bir hafta için bir alıcıya en çok deneme sayısı.</summary>
    public const int MaxAttempts = 3;

    /// <summary>Başarısız denemeden sonra yeniden denemeye kadar en az bekleme.</summary>
    public static readonly TimeSpan RetryInterval = TimeSpan.FromHours(1);

    /// <summary>Gönderirken kalmış (süreci ölmüş) kaydın yeniden alınabileceği süre.</summary>
    public static readonly TimeSpan StaleSendingAfter = TimeSpan.FromMinutes(15);

    private WeeklySummaryDispatch() { }

    public Guid Id { get; private set; }

    public Guid OrganizationId { get; private set; }

    /// <summary>Haftanın pazartesisi (kurum takvimi).</summary>
    public DateOnly WeekStart { get; private set; }

    public Guid UserId { get; private set; }

    public int Attempts { get; private set; }

    public WeeklySummaryDispatchStatus Status { get; private set; }

    public DateTimeOffset LastAttemptAt { get; private set; }

    public DateTimeOffset? SentAt { get; private set; }

    /// <summary>İyimser kilit (xmin): iki süreç aynı kaydı aynı anda yeniden alamaz.</summary>
    public uint Version { get; private set; }

    /// <summary>İlk deneme: kayıt gönderimden önce "gönderiliyor" olarak eklenir.</summary>
    public static WeeklySummaryDispatch Start(
        Guid organizationId,
        SummaryWeek week,
        Guid userId,
        DateTimeOffset now
    )
    {
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("Kurum kimliği boş olamaz.", nameof(organizationId));
        }

        if (userId == Guid.Empty)
        {
            throw new ArgumentException("Kullanıcı kimliği boş olamaz.", nameof(userId));
        }

        return new WeeklySummaryDispatch
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = organizationId,
            WeekStart = week.Monday,
            UserId = userId,
            Attempts = 1,
            Status = WeeklySummaryDispatchStatus.Sending,
            LastAttemptAt = now,
        };
    }

    /// <summary>
    /// Bu kayıt şimdi yeniden alınabilir mi: gönderilmemiş, deneme hakkı kalmış ve başarısızsa son denemeden en az bir
    /// saat, gönderirken kalmışsa en az 15 dakika geçmiş.
    /// </summary>
    public bool CanRetry(DateTimeOffset now) =>
        Status != WeeklySummaryDispatchStatus.Sent
        && Attempts < MaxAttempts
        && now - LastAttemptAt
            >= (Status == WeeklySummaryDispatchStatus.Failed ? RetryInterval : StaleSendingAfter);

    /// <summary>Yeni deneme: kayıt yeniden "gönderiliyor" olur ve deneme sayısı artar.</summary>
    public void Retry(DateTimeOffset now)
    {
        if (!CanRetry(now))
        {
            throw new InvalidOperationException("Bu gönderim şimdi yeniden denenemez.");
        }

        Attempts++;
        Status = WeeklySummaryDispatchStatus.Sending;
        LastAttemptAt = now;
    }

    public void MarkSent(DateTimeOffset now)
    {
        EnsureSending();
        Status = WeeklySummaryDispatchStatus.Sent;
        SentAt = now;
    }

    public void MarkFailed()
    {
        EnsureSending();
        Status = WeeklySummaryDispatchStatus.Failed;
    }

    private void EnsureSending()
    {
        if (Status != WeeklySummaryDispatchStatus.Sending)
        {
            throw new InvalidOperationException("Gönderim sürmüyor.");
        }
    }
}
