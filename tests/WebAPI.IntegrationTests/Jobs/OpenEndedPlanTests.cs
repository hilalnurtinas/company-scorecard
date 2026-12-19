using System.Net;
using System.Reflection;
using System.Text.Json;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.Persistence.Interceptors;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using CompanyScorecard.WebAPI.IntegrationTests.Scorecard;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace CompanyScorecard.WebAPI.IntegrationTests.Jobs;

/// <summary>
/// Spec 0033 — süresiz aylık tekrarlı: AC-2 (ilk plan 12/13 satır), AC-3 (okumada kayan ufuk; kurum saatiyle ay sınırı;
/// Görüntüleyici'nin okuması da uzatır; "geçmiş ay değişti" işareti yok), AC-4 (eşzamanlı okumada her dönem bir kez;
/// uzatma yazılamazsa hiçbir şey değişmez), AC-5 (İPTAL işin planı uzamaz; AKTİF süresiz iş tamamlanamaz), AC-6
/// (uzatılan satırda tahsilat, bölme, geri alma, GECİKTİ; projeksiyon), AC-7 (olay kaydı), AC-8 (iş yanıtında aylık
/// bedel) ve AC-9 (hep-ya-hiç, yetki, kiracı). Her test kendi kurumunu açar; ileri aylar paylaşılan saati
/// (<see cref="ApiFactory.Clock"/>) ilerletmeden, aynı veritabanında kendi saatiyle çalışan uygulamayla
/// (<see cref="CollectionRequests.AtInstant"/>) sınanır — paylaşılan saat ve diğer testler etkilenmez (plan R6).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class OpenEndedPlanTests(ApiFactory factory)
{
    private const string OpenEnded = "recurring_open_ended";
    private const string Monthly = "45.000,00";

    // Kurum saat dilimi Europe/Istanbul (UTC+3): ay sınırları kurum saatiyle.
    private static readonly DateTimeOffset LastSecondOfDecember = Istanbul(
        2026,
        12,
        31,
        23,
        59,
        59
    );
    private static readonly DateTimeOffset FirstSecondOfJanuary = Istanbul(2027, 1, 1, 0, 0, 0);
    private static readonly DateTimeOffset February = Istanbul(2027, 2, 10, 10, 0, 0);

    [Fact]
    public async Task WinQuote_OpenEnded_InitialPlan()
    {
        var (client, tenant, owner, customer) = await TenantAsync("Süresiz İlk Plan");
        var today = factory.Today();
        var sent = await client.SentAsync(owner, customer, "Bakım", today, today, Monthly);

        // Ay sayısı dikkate alınmaz (3 gönderilse de 12 satır).
        var body = QuoteWinRequests.WinBody(today, sent.Version(), OpenEnded, 3, today.Month());
        var preview = await client.PreviewBodyOkAsync(
            owner,
            sent.Id(),
            QuoteWinRequests.PreviewBodyOf(body)
        );
        preview.Text("contractAmount").ShouldBe("540000.00");
        preview.Text("total").ShouldBe("540000.00");
        preview.Text("difference").ShouldBe("0.00");
        preview.Has("errors").ShouldBeFalse();
        PreviewLines(preview)
            .ShouldBe(Enumerable.Range(0, 12).Select(i => (today.Month(i), "45000.00")));

        using (var response = await client.WinQuoteAsync(owner, sent.Id(), body))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await response.ReadElementAsync()).Text("amount").ShouldBe("45000.00");
        }

        var job = (await factory.JobsForQuoteAsync(tenant, sent.Id())).Single();
        job.Template.ShouldBe(AllocationTemplate.RecurringOpenEnded);
        job.ContractAmount.ShouldBe(540_000m);
        job.MonthlyAmount.ShouldBe(45_000m);
        job.Installments.ShouldBe(12);
        job.StartPeriod.ToString().ShouldBe(today.Month());
        job.Lines.OrderBy(l => l.Period)
            .Select(l => (l.Period.ToString(), l.Amount, l.Status))
            .ShouldBe(
                Enumerable
                    .Range(0, 12)
                    .Select(i => (today.Month(i), 45_000m, RevenueLineStatus.Pending))
            );
        job.Lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);

        // Başlangıç 12 ay ileri: 12 satır başlangıçtan.
        var ahead = await client.SentAsync(owner, customer, "İleri", today, today, Monthly);
        await client.WinOkAsync(owner, ahead, today, OpenEnded, null, today.Month(12));
        var aheadJob = (await factory.JobsForQuoteAsync(tenant, ahead.Id())).Single();
        aheadJob
            .Lines.OrderBy(l => l.Period)
            .Select(l => l.Period.ToString())
            .ShouldBe(Enumerable.Range(12, 12).Select(i => today.Month(i)));
        aheadJob.ContractAmount.ShouldBe(540_000m);

        // Başlangıç kuralları 0032'deki gibi: 400 ve hiçbir şey yazılmaz.
        var invalid = await client.SentAsync(owner, customer, "Geçersiz", today, today, Monthly);
        var before = await factory.TenantStateAsync(tenant);
        foreach (
            var (start, message) in new[]
            {
                (today.Month(-1), "Başlangıç dönemi kazanma ayından önce olamaz."),
                (today.Month(13), "Başlangıç dönemi en fazla 12 ay ileri olabilir."),
            }
        )
        {
            using var response = await client.WinQuoteAsync(
                owner,
                invalid.Id(),
                QuoteWinRequests.WinBody(today, invalid.Version(), OpenEnded, null, start)
            );
            (
                await response.ShouldBeProblemAsync(
                    HttpStatusCode.BadRequest,
                    "request.validation_failed"
                )
            )
                .FieldErrors()
                .ShouldBe([("startPeriod", message)]);
            await factory.ShouldBeUnchangedAsync(client, owner, tenant, invalid, before);
        }

        // Geçen ay tarihli kazanma ve geçen ay başlangıç (kurumun ayı Ocak): Aralık … Aralık + 12 = 13 satır.
        var past = await client.SentAsync(owner, customer, "Geçen ay", today, today, Monthly);
        await using var january = factory.AtInstant(Istanbul(2027, 1, 10, 10, 0, 0));
        using var januaryClient = january.CreateClient();
        var januaryOwner = await januaryClient.TokenForAsync(factory, tenant);
        await januaryClient.WinOkAsync(
            januaryOwner,
            past,
            new DateOnly(2026, 12, 20),
            OpenEnded,
            null,
            "2026-12"
        );
        var pastJob = (await factory.JobsForQuoteAsync(tenant, past.Id())).Single();
        pastJob.Installments.ShouldBe(13);
        pastJob
            .Lines.OrderBy(l => l.Period)
            .Select(l => l.Period.ToString())
            .ShouldBe(
                Enumerable.Range(0, 13).Select(i => new Period(2026, 12).AddMonths(i).ToString())
            );
        pastJob.ContractAmount.ShouldBe(585_000m);
        pastJob.Lines.Sum(l => l.Amount).ShouldBe(pastJob.ContractAmount);
    }

    [Fact]
    public async Task OpenEnded_Read_ExtendsAtMonthBoundary()
    {
        var (_, tenant, quote) = await DecemberJobAsync("Süresiz Ay Sınırı");

        // Kurum saatiyle 31 Aralık 23:59:59: ay değişmedi, plan uzamaz.
        var last = await ReadJobAtAsync(LastSecondOfDecember, tenant, quote);
        Periods(last).ShouldBe(MonthsFrom("2026-12", 12));
        last.Text("contractAmount").ShouldBe("540000.00");

        // 1 Ocak 00:00:00 (UTC hâlâ 31 Aralık): plan 2027-12'ye uzar; aynı ayda tekrar okumak satır eklemez.
        foreach (var _ in Enumerable.Range(0, 2))
        {
            var first = await ReadJobAtAsync(FirstSecondOfJanuary, tenant, quote);
            Periods(first).ShouldBe(MonthsFrom("2026-12", 13));
            first.Text("contractAmount").ShouldBe("585000.00");
        }

        // 2027-02: 14 satır 2028-01'e kadar, sözleşme ₺630.000,00 (spec örneği).
        var february = await ReadJobAtAsync(February, tenant, quote);
        Periods(february).ShouldBe(MonthsFrom("2026-12", 14));
        february.Text("contractAmount").ShouldBe("630000.00");
        february.JobLines().ShouldAllBe(l => l.Text("amount") == "45000.00");
        february.GetProperty("installments").GetInt32().ShouldBe(12);
        await ShouldHoldSumAsync(tenant, quote, 14);
    }

    [Fact]
    public async Task OpenEnded_Read_ByViewer_Extends()
    {
        var (_, tenant, quote) = await DecemberJobAsync("Süresiz Görüntüleyici");
        var viewer = await factory.AddUserAsync(tenant, "Görüntüleyici", UserRole.Viewer);

        // Görüntüleyici yalnız karneyi okur (Ocak): plan uzar — okuma handler'ı yazmaz, pipeline uzatır.
        await using (var january = factory.AtInstant(FirstSecondOfJanuary.AddDays(3)))
        {
            using var client = january.CreateClient();
            var token = await client.TokenForAsync(factory, viewer);
            await client.ScorecardOkAsync(token);
        }

        await ShouldHoldSumAsync(tenant, quote, 13);

        // Şubat: Görüntüleyici iş bölümünü okur; satırlar 2028-01'e kadar.
        await using var february = factory.AtInstant(February);
        using var februaryClient = february.CreateClient();
        var viewerToken = await februaryClient.TokenForAsync(factory, viewer);
        var job = await februaryClient.JobOkAsync(viewerToken, quote.Id());
        Periods(job).ShouldBe(MonthsFrom("2026-12", 14));
        job.Text("contractAmount").ShouldBe("630000.00");

        // Mart: Görüntüleyici gelir planı listesini okur.
        await using (var march = factory.AtInstant(Istanbul(2027, 3, 2, 9, 0, 0)))
        {
            using var client = march.CreateClient();
            var token = await client.TokenForAsync(factory, viewer);
            await client.ListLinesOkAsync(token);
        }

        await ShouldHoldSumAsync(tenant, quote, 15);

        // Görüntüleyici'nin kendi değiştirme yetkisi yine yoktur (hassas alan 4).
        using var cancel = await februaryClient.CancelJobAsync(
            viewerToken,
            job.JobId(),
            JobRequests.CancelBody("Deneme", job.Version())
        );
        await cancel.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
    }

    [Fact]
    public async Task OpenEnded_Extension_NoPastMonthFlag()
    {
        var (client, tenant, quote) = await DecemberJobAsync("Süresiz İşaret");
        var owner = await client.TokenForAsync(factory, tenant);
        var job = await client.JobOkAsync(owner, quote.Id());
        await client.CollectOkAsync(owner, job.JobLines()[0].Id(), "45.000,00", factory.Today());
        var before = await client.ScorecardOkAsync(owner);
        before.FlaggedPeriods().ShouldBeEmpty();

        await using var february = factory.AtInstant(February);
        using var februaryClient = february.CreateClient();
        var token = await februaryClient.TokenForAsync(factory, tenant);
        var scorecard = await februaryClient.ScorecardOkAsync(token);

        scorecard.FlaggedPeriods().ShouldBeEmpty();
        scorecard.ChartMonth("2026-12").Text("actualWhole").ShouldBe("45000");
        await ShouldHoldSumAsync(tenant, quote, 14);
        var corrections = 0;
        await factory.WithTenantDbAsync(tenant, async db =>
            corrections = await db.EventLog.CountAsync(e => e.PastMonthCorrection == true)
        );
        corrections.ShouldBe(0);
    }

    [Fact]
    public async Task OpenEnded_ConcurrentReads_EachPeriodOnce()
    {
        var (_, tenant, quote) = await DecemberJobAsync("Süresiz Eşzamanlı");
        await using var march = factory.AtInstant(Istanbul(2027, 3, 5, 9, 0, 0));
        using var client = march.CreateClient();
        var owner = await client.TokenForAsync(factory, tenant);
        var logged = FailureLogs();

        // 8 paralel okuma (iş, karne, gelir planı): her biri önce uzatır; iş satırı kilidi sıraya koyar.
        var reads = Enumerable
            .Range(0, 8)
            .Select(i =>
                (i % 4) switch
                {
                    0 => client.SendAsync(HttpMethod.Get, ScorecardRequests.BasePath, owner),
                    1 => client.ListLinesAsync(owner),
                    _ => client.GetJobAsync(owner, quote.Id()),
                }
            )
            .ToList();
        var responses = await Task.WhenAll(reads);
        foreach (var response in responses)
        {
            using (response)
            {
                response.StatusCode.ShouldBe(
                    HttpStatusCode.OK,
                    await response.Content.ReadAsStringAsync()
                );
            }
        }

        // Her dönem bir kez: 2026-12 … 2028-02 (15 satır), Σ = sözleşme = 15 × ₺45.000,00.
        var stored = await ShouldHoldSumAsync(tenant, quote, 15);
        stored.ContractAmount.ShouldBe(675_000m);
        var job = await client.JobOkAsync(owner, quote.Id());
        Periods(job).ShouldBe(MonthsFrom("2026-12", 15));
        job.Text("contractAmount").ShouldBe("675000.00");

        // Kilit sıraya koyar: bekleyen uzatmalar eklenecek ay bulmaz, xmin çakışmasına düşüp hata loglamaz
        // (review round 1 L-2 — kilit çalışmasaydı kaybedenler "Süresiz plan uzatılamadı" yazardı).
        FailureLogs().ShouldBe(logged);
    }

    // VERIFY round 1 F-1: iki uzatma, uzatılacak işleri listeledikten sonra bariyerde buluşur ve kilide birlikte gelir —
    // yarış her koşuda oluşur. Kilit sıraya koyar: her dönem bir kez, Σ = sözleşme, kaybeden hata loglamaz.
    [Fact]
    public async Task OpenEnded_RacedExtensions_LockSerializes()
    {
        var (_, tenant, quote) = await DecemberJobAsync("Süresiz Yarış");
        var logged = FailureLogs();
        await using var race = factory.WithFaultyJobs(Istanbul(2027, 3, 5, 9, 0, 0), "race");
        using var client = race.CreateClient();
        var owner = await client.TokenForAsync(factory, tenant);

        var responses = await Task.WhenAll(
            client.GetJobAsync(owner, quote.Id()),
            client.ListLinesAsync(owner)
        );
        foreach (var response in responses)
        {
            using (response)
            {
                response.StatusCode.ShouldBe(
                    HttpStatusCode.OK,
                    await response.Content.ReadAsStringAsync()
                );
            }
        }

        var stored = await ShouldHoldSumAsync(tenant, quote, 15);
        stored.ContractAmount.ShouldBe(675_000m);
        FailureLogs().ShouldBe(logged);
    }

    // Review round 1 L-1: kilidi alıp eklenecek ay bulamayan uzatma (yarışı kaybetmiş istek) işin sürümünü değiştirmez;
    // açık ekrandan gelen geçiş haksız 409 almaz.
    [Fact]
    public async Task OpenEnded_LockWithoutNewMonths_VersionUnchanged()
    {
        var (client, tenant, quote) = await DecemberJobAsync("Süresiz Boş Kilit");
        var owner = await client.TokenForAsync(factory, tenant);
        var job = await client.JobOkAsync(owner, quote.Id());
        var logged = FailureLogs();

        await using (var stale = factory.WithFaultyJobs(null, "stale-due"))
        {
            using var staleClient = stale.CreateClient();
            var again = await staleClient.JobOkAsync(owner, quote.Id());
            Periods(again).ShouldBe(Periods(job));
            again.Version().ShouldBe(job.Version());
        }

        FailureLogs().ShouldBe(logged);
        using var response = await client.CancelJobAsync(
            owner,
            job.JobId(),
            JobRequests.CancelBody("Müşteri sözleşmeyi feshetti.", job.Version())
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("after-save")]
    [InlineData("contract-rejected")]
    [InlineData("line-rejected")]
    public async Task OpenEnded_ExtensionFails_NothingChanges(string failure)
    {
        var (_, tenant, quote) = await DecemberJobAsync($"Süresiz Uzatma Hatası {failure}");
        var before = await factory.JobStateAsync(tenant);
        var events = (await factory.TenantStateAsync(tenant)).Events;
        var logged = FailureLogs();

        await using (var failing = factory.AtInstantWith(February, failure))
        {
            using var client = failing.CreateClient();
            var owner = await client.TokenForAsync(factory, tenant);

            // İstek sürer (uzatma hatası kullanıcıya yansımaz); plan ve sözleşme değişmez.
            var job = await client.JobOkAsync(owner, quote.Id());
            Periods(job).ShouldBe(MonthsFrom("2026-12", 12));
            job.Text("contractAmount").ShouldBe("540000.00");
        }

        (await factory.JobStateAsync(tenant)).ShouldBe(before);
        (await factory.TenantStateAsync(tenant)).Events.ShouldBe(events);
        await ShouldHoldSumAsync(tenant, quote, 12);
        FailureLogs().ShouldBeGreaterThan(logged);

        // Sonraki istek yeniden dener: sağlam uygulamada plan uzar.
        var extended = await ReadJobAtAsync(February, tenant, quote);
        Periods(extended).ShouldBe(MonthsFrom("2026-12", 14));
        extended.Text("contractAmount").ShouldBe("630000.00");
        await ShouldHoldSumAsync(tenant, quote, 14);
    }

    [Fact]
    public async Task OpenEnded_Cancelled_NotExtended()
    {
        var (_, tenant, quote) = await DecemberJobAsync("Süresiz İptal");

        // Ocak: iptal isteği de önce uzatır (plan R5); iptal edilen iş 13 satırlıdır.
        await using (var january = factory.AtInstant(Istanbul(2027, 1, 15, 10, 0, 0)))
        {
            using var client = january.CreateClient();
            var owner = await client.TokenForAsync(factory, tenant);
            var job = await client.JobOkAsync(owner, quote.Id());
            Periods(job).ShouldBe(MonthsFrom("2026-12", 13));
            var cancelled = await client.CancelJobOkAsync(
                owner,
                job,
                "Müşteri sözleşmeyi feshetti."
            );
            cancelled.Text("status").ShouldBe("cancelled");
        }

        var state = await factory.JobStateAsync(tenant);
        var logged = FailureLogs();

        // Mayıs: plan uzamaz; tahsil edilmemiş satırlar İPTAL.
        var may = await ReadJobAtAsync(Istanbul(2027, 5, 3, 9, 0, 0), tenant, quote);
        Periods(may).ShouldBe(MonthsFrom("2026-12", 13));
        may.Text("contractAmount").ShouldBe("585000.00");
        may.Text("status").ShouldBe("cancelled");
        may.JobLines().ShouldAllBe(l => l.Text("status") == "cancelled");
        (await factory.JobStateAsync(tenant)).ShouldBe(state);
        await ShouldHoldSumAsync(tenant, quote, 13);

        // Kapalı iş uzatılmaya hiç denenmez (domain ve sorgu koruyucuları): veritabanı tetikleyicisine düşen bir
        // deneme hata loglardı (VERIFY round 1 F-2).
        FailureLogs().ShouldBe(logged);
    }

    [Fact]
    public async Task OpenEnded_Active_CannotComplete()
    {
        var (client, tenant, quote) = await DecemberJobAsync("Süresiz Tamamlama");
        var owner = await client.TokenForAsync(factory, tenant);
        var job = await client.JobOkAsync(owner, quote.Id());
        await client.CollectOkAsync(owner, job.JobLines()[0].Id(), "45.000,00", factory.Today());
        job = await client.JobOkAsync(owner, quote.Id());
        var before = await factory.JobStateAsync(tenant);

        using var response = await client.CompleteJobAsync(
            owner,
            job.JobId(),
            JobRequests.CompleteBody(job.Version())
        );

        // Spec 0033 Req 6 (R-08, plan A-3): süresiz iş tamamlanamaz — tahsil bekleyen satırdan önce reddedilir.
        await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, "job.open_ended");
        (await factory.JobStateAsync(tenant)).ShouldBe(before);

        // İş AKTİF kalır ve planı sonraki ay uzar.
        var february = await ReadJobAtAsync(February, tenant, quote);
        february.Text("status").ShouldBe("active");
        Periods(february).ShouldBe(MonthsFrom("2026-12", 14));
    }

    // Spec 0033 Req 6, AC-5 (R-08, plan A-3): planlı satırların hepsi peşin tahsil edilmiş olsa da tamamlanamaz.
    [Fact]
    public async Task OpenEnded_PrepaidAll_CannotComplete()
    {
        var (client, tenant, quote) = await DecemberJobAsync("Süresiz Peşin");
        var owner = await client.TokenForAsync(factory, tenant);
        var job = await client.JobOkAsync(owner, quote.Id());
        foreach (var line in job.JobLines())
        {
            await client.CollectOkAsync(owner, line.Id(), "45.000,00", factory.Today());
        }

        job = await client.JobOkAsync(owner, quote.Id());
        job.JobLines().ShouldAllBe(l => l.Text("status") == "collected");
        var before = await factory.JobStateAsync(tenant);

        using var response = await client.CompleteJobAsync(
            owner,
            job.JobId(),
            JobRequests.CompleteBody(job.Version())
        );

        await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, "job.open_ended");
        (await factory.JobStateAsync(tenant)).ShouldBe(before);
        (await client.JobOkAsync(owner, quote.Id())).Text("status").ShouldBe("active");
    }

    [Fact]
    public async Task OpenEnded_ExtendedLine_CollectSplitReverseOverdue()
    {
        var (_, tenant, quote) = await DecemberJobAsync("Süresiz Uzatılan Satır");
        var collectedOn = new DateOnly(2027, 2, 10);

        await using (var february = factory.AtInstant(February))
        {
            using var client = february.CreateClient();
            var owner = await client.TokenForAsync(factory, tenant);
            var job = await client.JobOkAsync(owner, quote.Id());
            var extended = job.JobLines().Single(l => l.Text("period") == "2027-12");

            // Kısmi tahsilat uzatılan satırı böler; kalan aynı dönemde BEKLİYOR.
            await client.CollectOkAsync(owner, extended.Id(), "20.000,00", collectedOn);
            var split = await client.JobOkAsync(owner, quote.Id());
            split
                .JobLines()
                .Where(l => l.Text("period") == "2027-12")
                .Select(l => (l.Text("amount"), l.Text("status")))
                .ShouldBe([("20000.00", "collected"), ("25000.00", "pending")]);
            split.JobLines().Length.ShouldBe(15);
            split.Text("contractAmount").ShouldBe("630000.00");

            // Tahsilatı geri alma: satır BEKLİYOR'a döner, bölünmüş satır birleşmez.
            await client.ReverseOkAsync(owner, extended.Id(), "Dekont hatalı girildi.");
            var reversed = await client.JobOkAsync(owner, quote.Id());
            reversed
                .JobLines()
                .Where(l => l.Text("period") == "2027-12")
                .Select(l => (l.Text("amount"), l.Text("status")))
                .ShouldBe([("20000.00", "pending"), ("25000.00", "pending")]);
            await ShouldHoldSumAsync(tenant, quote, 15);
        }

        // 2028-01: dönemi geçen uzatılmış satırlar GECİKTİ; plan 2028-12'ye kadar uzar.
        var later = await ReadJobAtAsync(Istanbul(2028, 1, 15, 9, 0, 0), tenant, quote);
        var overdue = later.JobLines().Where(l => l.Text("period") == "2027-12").ToList();
        overdue.Count.ShouldBe(2);
        overdue.ShouldAllBe(l =>
            l.Text("status") == "overdue" && l.GetProperty("overdueDays").GetInt32() == 15
        );
        later.JobLines().Select(l => l.Text("period")).Distinct().Count().ShouldBe(25);
        later.JobLines().Last().Text("period").ShouldBe("2028-12");
        later.Text("contractAmount").ShouldBe("1125000.00");
        await ShouldHoldSumAsync(tenant, quote, 26);
    }

    [Fact]
    public async Task OpenEnded_Projection_AlwaysIncludesMonthlyAmount()
    {
        var (client, tenant, _) = await DecemberJobAsync("Süresiz Projeksiyon");
        var owner = await client.TokenForAsync(factory, tenant);
        (await client.ScorecardOkAsync(owner))
            .Projection()
            .Select(m => m.Text("plannedWhole"))
            .ShouldBe(["45000", "45000", "45000"]);

        // İş 11 ve 18 ay önce açılmış olsa da ileri 3 ayın planlı geliri her ay aylık bedeli içerir.
        foreach (
            var (instant, periods) in new[]
            {
                (Istanbul(2027, 11, 20, 9, 0, 0), new[] { "2027-12", "2028-01", "2028-02" }),
                (Istanbul(2028, 6, 1, 0, 0, 0), new[] { "2028-07", "2028-08", "2028-09" }),
            }
        )
        {
            await using var app = factory.AtInstant(instant);
            using var appClient = app.CreateClient();
            var token = await appClient.TokenForAsync(factory, tenant);
            var projection = (await appClient.ScorecardOkAsync(token)).Projection();
            projection.Periods().ShouldBe(periods);
            projection.Select(m => m.Text("plannedWhole")).ShouldBe(["45000", "45000", "45000"]);
        }
    }

    [Fact]
    public async Task WinQuote_OpenEnded_EventRow()
    {
        var (client, tenant, owner, customer) = await TenantAsync("Süresiz Olay");
        var today = factory.Today();
        var sent = await client.SentAsync(owner, customer, "Olay", today, today, Monthly);

        await client.WinOkAsync(owner, sent, today, OpenEnded, null, today.Month());

        var won = (await factory.EventsAsync(tenant, sent.Id())).Last();
        won.Type.ShouldBe(EventLogType.Won);
        won.JobNumber.ShouldBe("İŞ-001");
        won.AllocationTemplate.ShouldBe(AllocationTemplate.RecurringOpenEnded);
        won.Installments.ShouldBe(12);
        won.Date.ShouldBe(today);

        var history = await client.HistoryOkAsync(owner, sent.Id());
        history[^1].Text("type").ShouldBe("won");
        history[^1].Text("jobNumber").ShouldBe("İŞ-001");
        history[^1].Text("template").ShouldBe(OpenEnded);
        history[^1].GetProperty("installments").GetInt32().ShouldBe(12);

        // Olay kaydı güncellenemez ve silinemez (salt ekleme koruyucusu ve tetikleyici).
        foreach (var change in new[] { "modify", "remove" })
        {
            await factory.WithTenantDbAsync(tenant, async db =>
            {
                var row = await db.EventLog.SingleAsync(e => e.Id == won.Id);
                if (change == "modify")
                {
                    db.Entry(row).Property(e => e.Installments).CurrentValue = 24;
                }
                else
                {
                    db.EventLog.Remove(row);
                }

                (
                    await Should.ThrowAsync<InvalidOperationException>(() => db.SaveChangesAsync())
                ).Message.ShouldBe(AppendOnlyGuard.Message);
            });
        }

        await factory.WithTenantDbAsync(tenant, async db =>
        {
            var rows = db.EventLog.Where(e => e.Id == won.Id);
            (
                await Should.ThrowAsync<PostgresException>(() =>
                    rows.ExecuteUpdateAsync(setters => setters.SetProperty(e => e.Installments, 24))
                )
            ).SqlState.ShouldBe("P0001");
            (
                await Should.ThrowAsync<PostgresException>(() => rows.ExecuteDeleteAsync())
            ).SqlState.ShouldBe("P0001");
        });
        var after = (await factory.EventsAsync(tenant, sent.Id())).Last();
        after.Id.ShouldBe(won.Id);
        after.Installments.ShouldBe(12);
        after.AllocationTemplate.ShouldBe(AllocationTemplate.RecurringOpenEnded);
    }

    [Fact]
    public async Task OpenEnded_Extension_WritesNoEvent()
    {
        var (_, tenant, quote) = await DecemberJobAsync("Süresiz Olaysız Uzatma");
        var events = (await factory.TenantStateAsync(tenant)).Events;
        var jobId = (await factory.JobsForQuoteAsync(tenant, quote.Id())).Single().Id;
        var jobEvents = await factory.JobEventsAsync(tenant, jobId);

        var february = await ReadJobAtAsync(February, tenant, quote);

        Periods(february).ShouldBe(MonthsFrom("2026-12", 14));
        (await factory.TenantStateAsync(tenant)).Events.ShouldBe(events);
        (await factory.JobEventsAsync(tenant, jobId)).Count.ShouldBe(jobEvents.Count);
    }

    [Fact]
    public async Task GetJobForQuote_OpenEnded_MonthlyAmount()
    {
        var (client, tenant, quote) = await DecemberJobAsync("Süresiz Aylık Bedel");
        var owner = await client.TokenForAsync(factory, tenant);

        var job = await client.JobOkAsync(owner, quote.Id());
        job.Text("template").ShouldBe(OpenEnded);
        job.GetProperty("installments").GetInt32().ShouldBe(12);
        job.Text("contractAmount").ShouldBe("540000.00");
        job.Text("monthlyAmount").ShouldBe("45000.00");

        // Kısmi tahsilat satırı böler; aylık bedel satırlardan okunmaz.
        await client.CollectOkAsync(owner, job.JobLines()[0].Id(), "20.000,00", factory.Today());
        var split = await client.JobOkAsync(owner, quote.Id());
        split.JobLines().Length.ShouldBe(13);
        split.Text("monthlyAmount").ShouldBe("45000.00");

        // Uzadıkça sözleşme artar, aylık bedel değişmez (sözleşme ÷ ilk satır sayısı değildir).
        var february = await ReadJobAtAsync(February, tenant, quote);
        february.Text("contractAmount").ShouldBe("630000.00");
        february.Text("monthlyAmount").ShouldBe("45000.00");
        february.GetProperty("installments").GetInt32().ShouldBe(12);

        // Tüm roller okur.
        var viewer = await factory.AddUserAsync(tenant, "Okur", UserRole.Viewer);
        var viewerToken = await client.TokenForAsync(factory, viewer);
        (await client.JobOkAsync(viewerToken, quote.Id()))
            .Text("monthlyAmount")
            .ShouldBe("45000.00");
    }

    [Theory]
    [InlineData("throws")]
    [InlineData("after-insert")]
    public async Task WinQuote_OpenEnded_JobInsertFails_NothingWritten(string failure)
    {
        var (client, tenant, owner, customer) = await TenantAsync(
            $"Süresiz Kazanma Hatası {failure}"
        );
        var today = factory.Today();
        var sent = await client.SentAsync(owner, customer, "Atomik", today, today, Monthly);
        var before = await factory.TenantStateAsync(tenant);
        before.Counter.ShouldBeNull();

        await using (var failing = factory.WithFaultyJobs(null, failure))
        {
            using var failingClient = failing.CreateClient();
            using var response = await failingClient.WinQuoteAsync(
                owner,
                sent.Id(),
                QuoteWinRequests.WinBody(today, sent.Version(), OpenEnded, null, today.Month())
            );
            await response.ShouldBeProblemAsync(HttpStatusCode.InternalServerError, "server.error");
        }

        await factory.ShouldBeUnchangedAsync(client, owner, tenant, sent, before);

        // Yazılabildiğinde aynı kazanma uygulanır; numara atlanmamıştır.
        (await client.WinOkAsync(owner, sent, today, OpenEnded, null, today.Month()))
            .Text("jobNumber")
            .ShouldBe("İŞ-001");
        (await factory.TenantStateAsync(tenant)).ShouldBe((1, 12, before.Events + 1, (int?)1));
    }

    [Theory]
    [InlineData("finance")]
    [InlineData("viewer")]
    public async Task WinQuote_OpenEnded_FinanceViewer_Forbidden(string role)
    {
        var (client, tenant, owner, customer) = await TenantAsync($"Süresiz Rol {role}");
        var user = await factory.AddUserAsync(
            tenant,
            $"Rol {role}",
            role == "finance" ? UserRole.Finance : UserRole.Viewer
        );
        var session = await client.TokenForAsync(factory, user);
        var today = factory.Today();
        var sent = await client.SentAsync(owner, customer, "Rol", today, today, Monthly);
        var before = await factory.TenantStateAsync(tenant);
        var body = QuoteWinRequests.WinBody(today, sent.Version(), OpenEnded, null, today.Month());

        using (var response = await client.WinQuoteAsync(session, sent.Id(), body))
        {
            await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
        }

        using (
            var preview = await client.PreviewWinBodyAsync(
                session,
                sent.Id(),
                QuoteWinRequests.PreviewBodyOf(body)
            )
        )
        {
            await preview.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
        }

        await factory.ShouldBeUnchangedAsync(client, owner, tenant, sent, before);

        // Satış kazanır.
        var sales = await factory.AddUserAsync(tenant, "Satış", UserRole.Sales);
        var salesSession = await client.TokenForAsync(factory, sales);
        await client.WinOkAsync(salesSession, sent, today, OpenEnded, null, today.Month());
        (await factory.JobsForQuoteAsync(tenant, sent.Id()))
            .Single()
            .Template.ShouldBe(AllocationTemplate.RecurringOpenEnded);
    }

    [Fact]
    public async Task WinQuote_OpenEnded_OtherTenant_NotFound()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenantB = await client.TokenForAsync(factory, factory.TenantB);
        var bCustomer = await client.CreateCustomerIdAsync(tenantB, $"Gizli B Süresiz {token}");
        var today = factory.Today();
        var bSent = await client.SentAsync(tenantB, bCustomer, $"Gizli B {token}", today, today);
        var bBefore = await factory.TenantStateAsync(factory.TenantB);
        var aBefore = await factory.TenantStateAsync(factory.TenantA);
        var tenantA = await client.TokenForAsync(factory, factory.TenantA);
        var notFound = await (
            await client.GetJobAsync(tenantA, Guid.CreateVersion7())
        ).NotFoundBodyAsync();
        var body = QuoteWinRequests.WinBody(today, bSent.Version(), OpenEnded, null, today.Month());

        foreach (var id in new[] { bSent.Id(), Guid.CreateVersion7() })
        {
            (await (await client.WinQuoteAsync(tenantA, id, body)).NotFoundBodyAsync()).ShouldBe(
                notFound
            );
            (
                await (
                    await client.PreviewWinBodyAsync(
                        tenantA,
                        id,
                        QuoteWinRequests.PreviewBodyOf(body)
                    )
                ).NotFoundBodyAsync()
            ).ShouldBe(notFound);
        }

        await factory.ShouldBeUnchangedAsync(client, tenantB, factory.TenantB, bSent, bBefore);
        (await factory.TenantStateAsync(factory.TenantA)).ShouldBe(aBefore);
    }

    [Fact]
    public async Task OpenEnded_OtherTenantRead_DoesNotExtend()
    {
        var (_, tenant, quote) = await DecemberJobAsync("Süresiz Kiracı X");
        var (_, other, otherQuote) = await DecemberJobAsync("Süresiz Kiracı Y");
        var before = await factory.JobStateAsync(tenant);

        // Y'nin okuması (iş, karne, gelir planı) yalnız Y'nin işini uzatır.
        await using (var february = factory.AtInstant(February))
        {
            using var client = february.CreateClient();
            var token = await client.TokenForAsync(factory, other);
            await client.ScorecardOkAsync(token);
            await client.ListLinesOkAsync(token);
            Periods(await client.JobOkAsync(token, otherQuote.Id()))
                .ShouldBe(MonthsFrom("2026-12", 14));

            // X'in işi Y için yok; okuması da uzatmaz.
            using var foreign = await client.GetJobAsync(token, quote.Id());
            foreign.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }

        (await factory.JobStateAsync(tenant)).ShouldBe(before);
        await ShouldHoldSumAsync(tenant, quote, 12);

        // X kendi okumasıyla uzar.
        Periods(await ReadJobAtAsync(February, tenant, quote)).ShouldBe(MonthsFrom("2026-12", 14));
    }

    /// <summary>
    /// Kurumun saat diliminde (Europe/Istanbul, UTC+3) verilen an, UTC olarak (Npgsql <c>timestamptz</c>'e yalnız UTC
    /// yazar; docs/conventions.md, Known traps).
    /// </summary>
    private static DateTimeOffset Istanbul(
        int year,
        int month,
        int day,
        int hour,
        int minute,
        int second
    ) =>
        new DateTimeOffset(
            year,
            month,
            day,
            hour,
            minute,
            second,
            TimeSpan.FromHours(3)
        ).ToUniversalTime();

    private static string[] Periods(JsonElement job) =>
        [.. job.JobLines().Select(l => l.Text("period"))];

    private static string[] MonthsFrom(string start, int count) =>
        [.. Enumerable.Range(0, count).Select(i => Period.Parse(start).AddMonths(i).ToString())];

    private static (string Period, string Amount)[] PreviewLines(JsonElement preview) =>
        [
            .. preview
                .GetProperty("lines")
                .EnumerateArray()
                .Select(l => (l.Text("period"), l.Text("amount"))),
        ];

    private int FailureLogs() =>
        factory.CapturedLogs.Count(l =>
            l.Contains("Süresiz plan uzatılamadı", StringComparison.Ordinal)
        );

    /// <summary>Verilen anda çalışan uygulamada Sahip olarak işi okur.</summary>
    private async Task<JsonElement> ReadJobAtAsync(
        DateTimeOffset instant,
        TestTenant tenant,
        JsonElement quote
    )
    {
        await using var app = factory.AtInstant(instant);
        using var client = app.CreateClient();
        var token = await client.TokenForAsync(factory, tenant);
        return await client.JobOkAsync(token, quote.Id());
    }

    /// <summary>
    /// Saklanan iş: satır sayısı, dönemler tekil ve ardışık, Σ satır = sözleşme = aylık bedel × dönem sayısı (BR-6).
    /// </summary>
    private async Task<Job> ShouldHoldSumAsync(TestTenant tenant, JsonElement quote, int lines)
    {
        var job = (await factory.JobsForQuoteAsync(tenant, quote.Id())).Single();
        job.Lines.Count.ShouldBe(lines);
        job.Lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);
        var periods = job.Lines.Select(l => l.Period).Distinct().Order().ToList();
        periods.ShouldBe(Enumerable.Range(0, periods.Count).Select(job.StartPeriod.AddMonths));
        job.ContractAmount.ShouldBe(job.MonthlyAmount!.Value * periods.Count);
        return job;
    }

    /// <summary>Kendi kurumunda bugün (Aralık) ₺45.000,00 bedelli, Aralık başlangıçlı süresiz iş.</summary>
    private async Task<(HttpClient Client, TestTenant Tenant, JsonElement Quote)> DecemberJobAsync(
        string name
    )
    {
        var (client, tenant, owner, customer) = await TenantAsync(name);
        var today = factory.Today();
        today.Month().ShouldBe("2026-12");
        var sent = await client.SentAsync(owner, customer, name, today, today, Monthly);
        await client.WinOkAsync(owner, sent, today, OpenEnded, null, today.Month());
        await ShouldHoldSumAsync(tenant, sent, 12);
        return (client, tenant, sent);
    }

    private async Task<(
        HttpClient Client,
        TestTenant Tenant,
        string Owner,
        Guid Customer
    )> TenantAsync(string name)
    {
        var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"{name} {token}", UserRole.Owner);
        var owner = await client.TokenForAsync(factory, tenant);
        var customer = await client.CreateCustomerIdAsync(owner, $"{name} {token}");
        return (client, tenant, owner, customer);
    }
}

/// <summary>Spec 0033 testlerinin bozuk depo ve saatli uygulama kurucuları.</summary>
internal static class OpenEndedFaults
{
    /// <summary>Verilen anda, uzatması <paramref name="failure"/> ile bozulan uygulama.</summary>
    public static WebApplicationFactory<Program> AtInstantWith(
        this ApiFactory factory,
        DateTimeOffset instant,
        string failure
    ) => factory.WithFaultyJobs(instant, failure);

    /// <summary>
    /// İş deposu <see cref="FaultyJobRepository"/> ile sarılmış uygulama; <paramref name="instant"/> verilirse kendi
    /// saatiyle çalışır.
    /// </summary>
    public static WebApplicationFactory<Program> WithFaultyJobs(
        this ApiFactory factory,
        DateTimeOffset? instant,
        string failure
    ) =>
        factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                if (instant is { } at)
                {
                    services.RemoveAll<TimeProvider>();
                    services.AddSingleton<TimeProvider>(new FakeTimeProvider(at));
                }

                var original = services.Last(d => d.ServiceType == typeof(IJobRepository));
                services.Remove(original);
                // `race`: uygulama başına tek bariyer; iki uzatma listelemeden sonra buluşur (VERIFY round 1 F-1).
                var gate = failure == "race" ? new RaceGate(2) : null;
                services.AddScoped<IJobRepository>(provider => new FaultyJobRepository(
                    (IJobRepository)
                        ActivatorUtilities.CreateInstance(provider, original.ImplementationType!),
                    failure,
                    gate
                ));
            })
        );

    /// <summary>
    /// Test-yalnız <see cref="IJobRepository"/> dekoratörü. Kazanma: <c>throws</c> sayaca dokunmadan, <c>after-insert</c>
    /// iş ve satırlar yazıldıktan sonra düşer. Uzatma: <c>after-save</c> satırlar ve sözleşme tutarı yazıldıktan sonra
    /// (commit'ten önce) düşer; <c>contract-rejected</c> sözleşme tutarını 0 yapar, <c>line-rejected</c> eklenen bir
    /// satırın tutarını 0 yapar — veritabanı kısıtı aynı kaydın tamamını reddeder.
    /// </summary>
    private sealed class FaultyJobRepository(IJobRepository inner, string failure, RaceGate? gate)
        : IJobRepository
    {
        public async Task<Job> AddWithNextNumberAsync(
            Guid organizationId,
            Func<JobNumber, Job> create,
            CancellationToken cancellationToken
        )
        {
            if (failure == "throws")
            {
                throw new InvalidOperationException("Test: iş yazılamadı.");
            }

            var job = await inner.AddWithNextNumberAsync(organizationId, create, cancellationToken);
            if (failure == "after-insert")
            {
                throw new InvalidOperationException("Test: iş yazıldıktan sonra düştü.");
            }

            return job;
        }

        public Task<JobView?> GetByQuoteIdAsync(
            Guid quoteId,
            CancellationToken cancellationToken
        ) => inner.GetByQuoteIdAsync(quoteId, cancellationToken);

        // Spec 0036 (plan R3): geçiş yanıtı iş kimliğiyle okunur; aynen geçer.
        public Task<JobView?> GetViewByIdAsync(Guid jobId, CancellationToken cancellationToken) =>
            inner.GetViewByIdAsync(jobId, cancellationToken);

        public Task<JobDetailView?> GetDetailByIdAsync(
            Guid jobId,
            CancellationToken cancellationToken
        ) => inner.GetDetailByIdAsync(jobId, cancellationToken);

        public Task<IReadOnlyList<JobEventView>> ListEventsAsync(
            Guid jobId,
            CancellationToken cancellationToken
        ) => inner.ListEventsAsync(jobId, cancellationToken);

        public Task<Job?> GetForUpdateAsync(Guid jobId, CancellationToken cancellationToken) =>
            inner.GetForUpdateAsync(jobId, cancellationToken);

        public Task UpdateAsync(
            Job job,
            uint expectedVersion,
            CancellationToken cancellationToken
        ) => inner.UpdateAsync(job, expectedVersion, cancellationToken);

        // Spec 0034: geri alınmış satırın dönemi aynen geçer.
        public Task<Period?> GetLastReversedPeriodAsync(
            Guid jobId,
            CancellationToken cancellationToken
        ) => inner.GetLastReversedPeriodAsync(jobId, cancellationToken);

        // `stale-due`: yarışı kaybetmiş istek gibi, ufku dolu işi de uzatılacak sanır (kilit alınır, eklenecek ay yok).
        public async Task<IReadOnlyList<Guid>> ListOpenEndedDueAsync(
            Period horizon,
            CancellationToken cancellationToken
        )
        {
            var due = await inner.ListOpenEndedDueAsync(
                failure == "stale-due" ? horizon.AddMonths(1200) : horizon,
                cancellationToken
            );
            if (gate is not null && due.Count > 0)
            {
                await gate.ArriveAsync();
            }

            return due;
        }

        public Task<Job?> LockOpenEndedForExtensionAsync(
            Guid jobId,
            CancellationToken cancellationToken
        ) => inner.LockOpenEndedForExtensionAsync(jobId, cancellationToken);

        public async Task SaveOpenEndedExtensionAsync(Job job, CancellationToken cancellationToken)
        {
            switch (failure)
            {
                case "contract-rejected":
                    Set(job, nameof(Job.ContractAmount), 0m);
                    break;
                case "line-rejected":
                    Set(job.Lines[^1], nameof(RevenueLine.Amount), 0m);
                    break;
            }

            await inner.SaveOpenEndedExtensionAsync(job, cancellationToken);
            if (failure == "after-save")
            {
                throw new InvalidOperationException("Test: uzatma yazıldıktan sonra düştü.");
            }
        }

        public void Detach(Job job) => inner.Detach(job);

        private static void Set(object target, string property, object value) =>
            target
                .GetType()
                .GetProperty(property, BindingFlags.Public | BindingFlags.Instance)!
                .SetValue(target, value);
    }
}

/// <summary>
/// Test bariyeri: <paramref name="parties"/> katılımcı gelene kadar bekletir, sonra hepsini birlikte bırakır; sonraki
/// gelenler beklemez. Asılı kalmamak için 10 sn zaman aşımı (VERIFY round 1 F-1).
/// </summary>
internal sealed class RaceGate(int parties)
{
    private readonly TaskCompletionSource all = new(
        TaskCreationOptions.RunContinuationsAsynchronously
    );
    private int arrived;

    public Task ArriveAsync()
    {
        if (Interlocked.Increment(ref arrived) >= parties)
        {
            all.TrySetResult();
        }

        return all.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }
}
