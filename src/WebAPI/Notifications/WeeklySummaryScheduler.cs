using CompanyScorecard.Application.Features.Notifications.RunWeeklySummaries;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.Notifications;

/// <summary>
/// Haftalık özet zamanlayıcısı (spec 0038 Req 1, ADR-0012): WebAPI sürecinde dakikada bir, saati
/// <see cref="TimeProvider"/>'dan alarak <see cref="RunWeeklySummariesCommand"/>'ı gönderir. Hangi kurumun penceresinde
/// olduğu ve kime gönderileceği komutun işidir; birden çok süreçte çalışma gönderim kaydının benzersiz anahtarıyla
/// güvenlidir. Testlerde kapalıdır (<c>WeeklySummary:SchedulerEnabled=false</c>); testler komutu doğrudan çağırır.
/// Bir turun hatası loglanır (kişisel veri yok) ve sonraki dakika yeniden denenir.
/// </summary>
public sealed class WeeklySummaryScheduler(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<WeeklySummaryScheduler> logger
) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, timeProvider);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope
                    .ServiceProvider.GetRequiredService<ISender>()
                    .Send(new RunWeeklySummariesCommand(timeProvider.GetUtcNow()), stoppingToken);
            }
            catch (Exception exception)
                when (exception is not OperationCanceledException
                    || !stoppingToken.IsCancellationRequested
                )
            {
                logger.LogError(
                    "Haftalık özet turu çalışmadı; sonraki dakika yeniden denenir. Hata türü {ErrorType}.",
                    exception.GetType().Name
                );
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
