using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Notifications;

/// <summary>
/// Haftalık özet testlerinin kendi uygulaması ve PostgreSQL konteyneri (spec 0038): özet komutu veritabanındaki her
/// kurumu gezer; ayrı konteyner, diğer testlerin kurumlarının ve saatinin bu testlere karışmamasını sağlar. Saat
/// pazartesi 21.12.2026 08:00'e (İstanbul) alınır ve testlerde değişmez: karne aynı anda okunur (AC-1), veri bu ana kadar
/// tarihlenebilir. Komut her testte açıkça verilen anla çalıştırılır (zamanlayıcı testte kapalı).
/// </summary>
public sealed class WeeklySummaryFixture : IAsyncLifetime
{
    /// <summary>Pazartesi 21.12.2026 08:00, İstanbul (05:00 UTC).</summary>
    public static readonly DateTimeOffset Now = new(2026, 12, 21, 5, 0, 0, TimeSpan.Zero);

    public ApiFactory Factory { get; } = new();

    public async Task InitializeAsync()
    {
        await Factory.InitializeAsync();
        Factory.Clock.SetUtcNow(Now);
    }

    public Task DisposeAsync() => ((IAsyncLifetime)Factory).DisposeAsync();
}

[CollectionDefinition(Name)]
public sealed class WeeklySummaryCollection : ICollectionFixture<WeeklySummaryFixture>
{
    public const string Name = "weekly-summary";
}
