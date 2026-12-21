using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Notifications.RunWeeklySummaries;

/// <summary>
/// Haftalık özet sistem komutu (spec 0038 Req 1, 12, 13; ADR-0012): zamanlayıcı dakikada bir gönderir; testler doğrudan
/// çağırır. HTTP ucu yoktur, rolü yoktur, kurum kimliği taşımaz (yasak 6). Kurumlar yalnız
/// <see cref="IOrganizationDirectory"/>'den (kimlik + saat dilimi) okunur; kurum saatine göre pencerede (pazartesi
/// 08:00 ≤ t &lt; 12:00) olan her kurum için o kuruma bağlı yeni bir DI kapsamında (<see cref="ISystemTenantScope"/>)
/// <see cref="WeeklySummaryOrganizationRun"/> çalışır — bütün okumalar ve yazmalar kiracı filtresi altındadır. Bir
/// kurumun hatası diğerlerini durdurmaz; log yalnız kurum kimliği ve hata türünü yazar. Yanıt: gönderilen e-posta sayısı.
/// </summary>
public sealed record RunWeeklySummariesCommand(DateTimeOffset Now) : IRequest<int>;

public sealed class RunWeeklySummariesCommandHandler(
    IOrganizationDirectory directory,
    ISystemTenantScope systemScope,
    ILogger<RunWeeklySummariesCommandHandler> logger
) : IRequestHandler<RunWeeklySummariesCommand, int>
{
    public async Task<int> Handle(
        RunWeeklySummariesCommand request,
        CancellationToken cancellationToken
    )
    {
        // Zaman damgaları UTC yazılır (timestamptz; docs/conventions.md, Known traps).
        var now = request.Now.ToUniversalTime();
        var sent = 0;
        foreach (var organization in await directory.ListAsync(cancellationToken))
        {
            try
            {
                var local = SummaryWeek.LocalTime(now, organization.TimeZoneId);
                if (SummaryWeek.InWindow(local) is not { } week)
                {
                    continue;
                }

                sent += await systemScope.RunAsync(
                    organization.OrganizationId,
                    (services, token) =>
                        services
                            .GetRequiredService<WeeklySummaryOrganizationRun>()
                            .RunAsync(week, local, now, token),
                    cancellationToken
                );
            }
            catch (Exception exception)
                when (exception is not OperationCanceledException
                    || !cancellationToken.IsCancellationRequested
                )
            {
                // KVKK: istisna iletisi alıcı adresi taşıyabilir; yalnız kurum kimliği ve hata türü yazılır.
                logger.LogError(
                    "Haftalık özet hazırlanamadı. Kurum {OrganizationId}, hata türü {ErrorType}.",
                    organization.OrganizationId,
                    exception.GetType().Name
                );
            }
        }

        return sent;
    }
}
