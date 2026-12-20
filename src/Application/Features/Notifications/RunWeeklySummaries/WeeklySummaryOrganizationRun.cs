using CompanyScorecard.Application.Common.Notifications;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Application.Features.Jobs.Commands.ExtendOpenEndedPlans;
using CompanyScorecard.Application.Features.Notifications.Content;
using CompanyScorecard.Domain.Notifications;
using Microsoft.Extensions.Logging;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Notifications.RunWeeklySummaries;

/// <summary>
/// Bir kurumun o haftaki özeti (spec 0038 Req 2, 3, 12; plan R1–R4). Kurumun sistem kapsamında çalışır: kiracı
/// bağlamı yalnız o kurumdur (kullanıcısız). Sıra: alıcılar (etkin, tercihi açık ya da rol varsayılanı) → bu hafta için
/// alınabilecek olanlar (kayıt yok ya da yeniden denenebilir) → boş kurum kuralı → Jobs'un süresiz plan uzatması
/// (ADR-0011: rakamlar karneyle birebir olsun diye önce) → içerik (hazırlama anında) → her alıcı için önce gönderim kaydı
/// (benzersiz anahtar: ikinci süreç alamaz), sonra tek alıcılı e-posta, sonra sonuç. Bir alıcının hatası diğerlerini
/// durdurmaz. Adres, ad ve içerik loglanmaz ve kayda yazılmaz (KVKK).
/// </summary>
public sealed class WeeklySummaryOrganizationRun(
    ITenantContext tenantContext,
    IWeeklySummaryStore store,
    IScorecardReadModel readModel,
    IOrganizationRepository organizations,
    WeeklySummaryComposer composer,
    WeeklySummaryLinks links,
    IUnsubscribeTokens tokens,
    IEmailSender emailSender,
    ISender sender,
    ILogger<WeeklySummaryOrganizationRun> logger
)
{
    public async Task<int> RunAsync(
        SummaryWeek week,
        DateTimeOffset preparedAt,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var organizationId = tenantContext.OrganizationId
            ?? throw new InvalidOperationException("Sistem kapsamı bir kuruma bağlı değil.");

        var recipients = (await store.ListActiveUsersAsync(cancellationToken))
            .Where(u => u.Enabled)
            .ToList();
        if (recipients.Count == 0)
        {
            return 0;
        }

        var dispatches = (
            await store.ListDispatchesAsync(week.Monday, cancellationToken)
        ).ToDictionary(d => d.UserId);
        var due = recipients
            .Where(r => !dispatches.TryGetValue(r.UserId, out var d) || d.CanRetry(now))
            .ToList();
        if (due.Count == 0)
        {
            return 0;
        }

        // Boş kurum (Req 3): teklif, iş, hedef ve gider yoksa o hafta özet yok.
        if (
            !await readModel.HasAnyDataAsync(cancellationToken)
            && !await readModel.HasAnyExpenseAsync(cancellationToken)
        )
        {
            return 0;
        }

        await ExtendPlansAsync(organizationId, cancellationToken);

        var organization = await organizations.GetAsync(organizationId, cancellationToken);
        if (organization is null)
        {
            return 0;
        }

        var content = await composer.ComposeAsync(
            organization.Name,
            week,
            preparedAt,
            cancellationToken
        );

        var sent = 0;
        foreach (var recipient in due)
        {
            var dispatch = await ClaimAsync(
                organizationId,
                week,
                recipient.UserId,
                dispatches.GetValueOrDefault(recipient.UserId),
                now,
                cancellationToken
            );
            if (dispatch is null)
            {
                continue;
            }

            var message = WeeklySummaryMessage.Render(
                content,
                links,
                tokens.Create(organizationId, recipient.UserId, now),
                recipient.Email
            );
            try
            {
                await emailSender.SendAsync(message, cancellationToken);
                dispatch.MarkSent(now);
                sent++;
            }
            catch (Exception exception)
                when (exception is not OperationCanceledException
                    || !cancellationToken.IsCancellationRequested
                )
            {
                dispatch.MarkFailed();

                // KVKK (plan R3): SMTP hatası alıcı adresini taşıyabilir; yalnız kimlikler ve hata türü.
                logger.LogWarning(
                    "Haftalık özet gönderilemedi. Kurum {OrganizationId}, kullanıcı {UserId}, deneme {Attempt}, hata türü {ErrorType}.",
                    organizationId,
                    recipient.UserId,
                    dispatch.Attempts,
                    exception.GetType().Name
                );
            }

            try
            {
                await store.TrySaveDispatchAsync(dispatch, cancellationToken);
            }
            catch (Exception exception)
                when (exception is not OperationCanceledException
                    || !cancellationToken.IsCancellationRequested
                )
            {
                // Review 0038 L-3: e-posta gitmiş olabilir; sonucun kaydı düşse de kalan alıcılar sürer. Kayıt
                // "gönderiliyor"da kalırsa 15 dakika sonra yeniden alınabilir (en az bir kez, ADR-0012). KVKK: hata
                // iletisi adres taşıyabilir; yalnız kimlikler ve hata türü.
                logger.LogError(
                    "Haftalık özet gönderim kaydı yazılamadı. Kurum {OrganizationId}, kullanıcı {UserId}, deneme {Attempt}, hata türü {ErrorType}.",
                    organizationId,
                    recipient.UserId,
                    dispatch.Attempts,
                    exception.GetType().Name
                );
            }
        }

        return sent;
    }

    /// <summary>
    /// Bu hafta bu alıcıyı alır: kayıt yoksa "gönderiliyor" olarak ekler, varsa (başarısız ya da yarıda kalmış) yeniden
    /// denemeye geçirir. Başka süreç önce aldıysa <c>null</c>.
    /// </summary>
    private async Task<WeeklySummaryDispatch?> ClaimAsync(
        Guid organizationId,
        SummaryWeek week,
        Guid userId,
        WeeklySummaryDispatch? existing,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        if (existing is null)
        {
            var dispatch = WeeklySummaryDispatch.Start(organizationId, week, userId, now);
            return await store.TryAddDispatchAsync(dispatch, cancellationToken) ? dispatch : null;
        }

        existing.Retry(now);
        return await store.TrySaveDispatchAsync(existing, cancellationToken) ? existing : null;
    }

    /// <summary>
    /// Süresiz planların kayan ufku (ADR-0011, ADR-0012): sahibi modülün sistem komutu kurumun kapsamında gönderilir;
    /// düşerse loglanır ve özet sürer.
    /// </summary>
    private async Task ExtendPlansAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        try
        {
            await sender.Send(new ExtendOpenEndedPlansCommand(), cancellationToken);
        }
        catch (Exception exception)
            when (exception is not OperationCanceledException
                || !cancellationToken.IsCancellationRequested
            )
        {
            logger.LogError(
                "Haftalık özet öncesi süresiz plan uzatılamadı. Kurum {OrganizationId}, hata türü {ErrorType}.",
                organizationId,
                exception.GetType().Name
            );
        }
    }
}
