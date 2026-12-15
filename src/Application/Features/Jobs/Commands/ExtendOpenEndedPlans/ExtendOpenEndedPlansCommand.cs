using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Jobs;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.Application.Features.Jobs.Commands.ExtendOpenEndedPlans;

/// <summary>
/// Süresiz planların kayan ufku (spec 0033 Req 4, 5; BR-14; ADR-0011): oturumun kurumundaki AKTİF süresiz işlerin
/// planını kurumun bu ayının 11 ay sonrasına kadar uzatır. İç sistem komutudur: HTTP ucu yoktur, rolü yoktur ve
/// kimseye atfedilmez (olay yazılmaz, Req 7); yalnız <c>OpenEndedHorizonBehavior</c> gönderir (mimari test). Kurum
/// kimliği taşımaz: yalnız oturumun kiracı bağlamından gelir (yasak 6). Uzatılacak iş yoksa (kısmi indeksli varlık
/// sorgusu) hiçbir şey yazmadan döner. Varsa her iş kendi transaction'ında kilitlenir, eksik aylar ve sözleşme tutarı
/// artışı tek kayıtta yazılır ve commit edilir (plan R3, R4). Yanıt: eklenen satır sayısı.
/// </summary>
public sealed record ExtendOpenEndedPlansCommand : IRequest<int>;

public sealed class ExtendOpenEndedPlansCommandHandler(
    ITenantContext tenantContext,
    IJobRepository jobs,
    IChainTransaction chain,
    TimeProvider timeProvider
) : IRequestHandler<ExtendOpenEndedPlansCommand, int>
{
    public async Task<int> Handle(
        ExtendOpenEndedPlansCommand request,
        CancellationToken cancellationToken
    )
    {
        if (tenantContext.OrganizationId is null)
        {
            // Oturumsuz istekte dokunulacak kurum yok.
            return 0;
        }

        var now = timeProvider.GetUtcNow();
        var currentMonth = Period.FromDate(OrganizationClock.Today(now));
        var horizon = currentMonth.AddMonths(Allocation.OpenEndedHorizonMonths);
        var due = await jobs.ListOpenEndedDueAsync(horizon, cancellationToken);
        if (due.Count == 0)
        {
            return 0;
        }

        var added = 0;
        List<Exception> failures = [];
        foreach (var jobId in due)
        {
            Job? job = null;
            try
            {
                added += await chain.ExecuteAsync(
                    async token =>
                    {
                        // Kilit altında yeniden okunur: eşzamanlı bir uzatma bu ayları eklediyse eklenecek ay yoktur;
                        // iş bu arada kapandıysa (null) dokunulmaz.
                        job = await jobs.LockOpenEndedForExtensionAsync(jobId, token);
                        var lines = job?.ExtendOpenEnded(currentMonth, now) ?? [];
                        if (job is null || lines.Count == 0)
                        {
                            // Yazacak bir şey yok: kilit için yazılan satır sürümü (xmin) commit edilmez, transaction
                            // geri alınır — aksi hâlde işin sürümü boşuna değişir ve açık ekran haksız 409 alır
                            // (review round 1 L-1).
                            throw new NothingToExtendException();
                        }

                        await jobs.SaveOpenEndedExtensionAsync(job, token);
                        return lines.Count;
                    },
                    cancellationToken
                );
            }
            catch (NothingToExtendException)
            {
                // Eşzamanlı bir uzatma bu ayları ekledi ya da iş kapandı; geri alındı, hata değil.
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Bir işin uzatması düşerse (transaction geri alındı) diğerleri yine uzar; sonraki istek yeniden dener.
                failures.Add(exception);
            }
            finally
            {
                if (job is not null)
                {
                    jobs.Detach(job);
                }
            }
        }

        if (failures.Count > 0)
        {
            throw new AggregateException("Süresiz plan uzatılamadı.", failures);
        }

        return added;
    }
}

/// <summary>Kilit alındıktan sonra eklenecek ay kalmadığında transaction'ı geri aldırır (review round 1 L-1).</summary>
internal sealed class NothingToExtendException : Exception;
