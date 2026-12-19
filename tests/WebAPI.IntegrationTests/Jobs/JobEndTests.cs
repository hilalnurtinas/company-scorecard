using System.Globalization;
using System.Net;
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
using Npgsql;

namespace CompanyScorecard.WebAPI.IntegrationTests.Jobs;

/// <summary>
/// Spec 0034 — süresiz işi sonlandırma: AC-1 (yetki ve uygunluk), AC-2 (son ay sınırları; geçmiş ay; geri alınmış
/// satır), AC-3 (önizleme sunucudan, hiçbir şey yazmaz), AC-4 (Ekim 2026 başlangıçlı 14 satır → Mart 2027'de 6 satır,
/// Σ = sözleşme), AC-5 (plan uzamaz; 0031 kuralıyla tamamlanır; ikinci sonlandırma yok), AC-6 (hep-ya-hiç, sürüm,
/// eşzamanlı okumalar), AC-7 (olay ve Geçmiş), AC-8 (toplamlar; "geçmiş ay değişti" yok) ve AC-10 (kiracı, oturum).
/// Her test kendi kurumunu açar; ileri aylar paylaşılan saati ilerletmeden kendi saatli uygulamasıyla
/// (<see cref="CollectionRequests.AtInstant"/>) sınanır. Paylaşılan saat 2026-12-06: bu ay Aralık 2026, en geç son ay
/// Kasım 2027.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class JobEndTests(ApiFactory factory)
{
    private const string OpenEnded = "recurring_open_ended";
    private const string Monthly = "45.000,00";
    private const string CannotEnd = "Bu iş sonlandırılamaz.";
    private static readonly DateOnly October = new(2026, 10, 1);

    [Theory]
    [InlineData("sales")]
    [InlineData("viewer")]
    public async Task EndJob_SalesAndViewer_Forbidden(string role)
    {
        var (client, tenant, owner, quote) = await OctoberJobAsync($"Sonlandırma Rol {role}");
        var user = await factory.AddUserAsync(
            tenant,
            $"Rol {role}",
            role == "sales" ? UserRole.Sales : UserRole.Viewer
        );
        var session = await client.TokenForAsync(factory, user);
        var job = await client.JobOkAsync(owner, quote.Id());
        var before = await EndStateAsync(tenant);

        using (
            var response = await client.EndJobAsync(session, job.JobId(), "2027-03", job.Version())
        )
        {
            await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
        }

        using (var preview = await client.PreviewEndAsync(session, job.JobId(), "2027-03"))
        {
            await preview.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
        }

        (await EndStateAsync(tenant)).ShouldBe(before);

        // Rol işi okur; sonlandırılmamış görünür.
        var read = await client.JobOkAsync(session, quote.Id());
        read.Has("endedPeriod").ShouldBeFalse();
    }

    [Theory]
    [InlineData("not-open-ended")]
    [InlineData("already-ended")]
    [InlineData("completed")]
    [InlineData("cancelled")]
    public async Task EndJob_NotEligible_Rejected(string state)
    {
        var (client, tenant, owner, customer) = await TenantAsync($"Sonlandırılamaz {state}");
        JsonElement job;
        if (state is "not-open-ended" or "completed")
        {
            (var quote, job) = await client.NewJobAsync(owner, customer, $"Eşit {state}");
            if (state == "completed")
            {
                job = await client.CompleteJobOkAsync(
                    owner,
                    await client.CollectAllAsync(factory, owner, quote, job)
                );
                job.Text("status").ShouldBe("completed");
            }
        }
        else
        {
            var quote = await OctoberQuoteAsync(client, owner, customer, $"Süresiz {state}");
            job = await client.JobOkAsync(owner, quote.Id());
            job =
                state == "already-ended"
                    ? await client.EndJobOkAsync(owner, job, "2027-03")
                    : await client.CancelJobOkAsync(owner, job, "Müşteri sözleşmeyi feshetti.");
        }

        var before = await EndStateAsync(tenant);

        using (
            var response = await client.EndJobAsync(owner, job.JobId(), "2027-02", job.Version())
        )
        {
            (await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, "job.cannot_end"))
                .Text("title")
                .ShouldBe(CannotEnd);
        }

        using (var preview = await client.PreviewEndAsync(owner, job.JobId(), "2027-02"))
        {
            (await preview.ShouldBeProblemAsync(HttpStatusCode.Conflict, "job.cannot_end"))
                .Text("title")
                .ShouldBe(CannotEnd);
        }

        (await EndStateAsync(tenant)).ShouldBe(before);
    }

    [Fact]
    public async Task EndJob_PeriodBounds()
    {
        var (client, tenant, owner, quote) = await OctoberJobAsync("Sonlandırma Sınır");
        var job = await client.JobOkAsync(owner, quote.Id());

        // Tahsilatsız iş: en erken başlangıç dönemi.
        (await client.PreviewEndOkAsync(owner, job.JobId(), "2026-10"))
            .Text("earliestPeriod")
            .ShouldBe("2026-10");
        await ShouldRejectPeriodAsync(
            client,
            tenant,
            owner,
            job,
            "2026-09",
            "Son ay başlangıç döneminden (Ekim 2026) önce olamaz."
        );

        // Tahsil edilmiş son ay (Kasım 2026) ve bu ay + 11 (Kasım 2027) kabul; bir ay öncesi ve sonrası reddedilir.
        await CollectAsync(client, owner, job, "2026-10", "2026-11");
        job = await client.JobOkAsync(owner, quote.Id());
        var earliest = await client.PreviewEndOkAsync(owner, job.JobId(), "2026-11");
        (earliest.Text("earliestPeriod"), earliest.Text("latestPeriod")).ShouldBe(
            ("2026-11", "2027-11")
        );
        (await client.PreviewEndOkAsync(owner, job.JobId(), "2027-11"))
            .GetProperty("removedCount")
            .GetInt32()
            .ShouldBe(0);

        // Varsayılan (bu ay, kurum saatiyle) kabul edilir.
        (await client.PreviewEndOkAsync(owner, job.JobId(), factory.Today().Month()))
            .Text("endPeriod")
            .ShouldBe("2026-12");

        await ShouldRejectPeriodAsync(
            client,
            tenant,
            owner,
            job,
            "2026-10",
            "Son ay tahsil edilmiş son aydan (Kasım 2026) önce olamaz."
        );
        await ShouldRejectPeriodAsync(
            client,
            tenant,
            owner,
            job,
            "2027-12",
            "Son ay en fazla Kasım 2027 olabilir."
        );
        foreach (var invalid in new[] { "", "2027-13", "Mart 2027", "2027-3" })
        {
            await ShouldRejectPeriodAsync(client, tenant, owner, job, invalid, "Son ayı seçin.");
        }

        // En erken sınır kabul edilir: Kasım 2026'dan sonraki 12 satır silinir.
        var ended = await client.EndJobOkAsync(owner, job, "2026-11");
        ended.Text("endedPeriod").ShouldBe("2026-11");
        ended.JobLines().Select(l => l.Text("period")).ShouldBe(["2026-10", "2026-11"]);
        ended.Text("contractAmount").ShouldBe("90000.00");
        await ShouldHoldSumAsync(tenant, quote, 2);
    }

    [Fact]
    public async Task EndJob_PastMonth_RemovesOverdue()
    {
        var (client, tenant, owner, quote) = await OctoberJobAsync("Sonlandırma Geçmiş Ay");
        var job = await client.JobOkAsync(owner, quote.Id());
        await CollectAsync(client, owner, job, "2026-10");
        job = await client.JobOkAsync(owner, quote.Id());
        job.JobLines()[1].Text("status").ShouldBe("overdue");

        // Geçmiş ay (Ekim 2026) seçilebilir; sonrasındaki GECİKTİ (Kasım) ve BEKLİYOR satırlar silinir.
        var ended = await client.EndJobOkAsync(owner, job, "2026-10");

        ended
            .JobLines()
            .Select(l => (l.Text("period"), l.Text("status")))
            .ShouldBe([("2026-10", "collected")]);
        ended.Text("contractAmount").ShouldBe("45000.00");
        ended.Text("endedPeriod").ShouldBe("2026-10");
        ended.Text("status").ShouldBe("active");
        await ShouldHoldSumAsync(tenant, quote, 1);
        var summary = await client.CollectionSummaryOkAsync(owner);
        summary.GetProperty("overdueCount").GetInt32().ShouldBe(0);
        summary.Text("overdueWhole").ShouldBe("0");
    }

    [Fact]
    public async Task EndJob_ReversedLine_IsEarliestBound()
    {
        var (client, tenant, owner, quote) = await OctoberJobAsync("Sonlandırma Geri Alma");
        var job = await client.JobOkAsync(owner, quote.Id());
        var january = job.JobLines().Single(l => l.Text("period") == "2027-01");
        await client.CollectOkAsync(owner, january.Id(), Monthly, factory.Today());
        await client.ReverseOkAsync(owner, january.Id(), "Banka iadesi");
        job = await client.JobOkAsync(owner, quote.Id());
        job.JobLines().ShouldAllBe(l => l.Text("status") != "collected");
        var reversals = await factory.ReversalsAsync(tenant);
        reversals.Single().RevenueLineId.ShouldBe(january.Id());

        // Geri alınmış satır BEKLİYOR görünür ama tahsilat geçmişi vardır: en erken son ay onun dönemidir.
        var preview = await client.PreviewEndOkAsync(owner, job.JobId(), "2027-01");
        preview.Text("earliestPeriod").ShouldBe("2027-01");
        preview.GetProperty("collectedCount").GetInt32().ShouldBe(0);
        await ShouldRejectPeriodAsync(
            client,
            tenant,
            owner,
            job,
            "2026-12",
            "Son ay tahsil edilmiş son aydan (Ocak 2027) önce olamaz."
        );

        var ended = await client.EndJobOkAsync(owner, job, "2027-01");

        ended
            .JobLines()
            .Select(l => l.Text("period"))
            .ShouldBe(["2026-10", "2026-11", "2026-12", "2027-01"]);
        ended.Text("contractAmount").ShouldBe("180000.00");
        await ShouldHoldSumAsync(tenant, quote, 4);

        // Satır ve geri alma kaydı değişmez.
        var line = (await factory.LinesOfJobAsync(tenant, job.JobId())).Single(l =>
            l.Id == january.Id()
        );
        (line.Amount, line.Status).ShouldBe((45_000m, RevenueLineStatus.Pending));
        var after = (await factory.ReversalsAsync(tenant)).Single();
        (after.Id, after.RevenueLineId, after.Amount, after.Reason).ShouldBe(
            (reversals[0].Id, january.Id(), 45_000m, "Banka iadesi")
        );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EndJob_CollectedWhileOpen_RecheckedEarliest(bool reversed)
    {
        var (client, tenant, owner, quote) = await OctoberJobAsync(
            $"Sonlandırma Açıkken Tahsil {reversed}"
        );
        var opened = await client.JobOkAsync(owner, quote.Id());
        var may = opened.JobLines().Single(l => l.Text("period") == "2027-05");

        // Diyalog açıkken Mayıs 2027 tahsil edildi (ve geri alındı): son ay sunucuda yeniden denetlenir.
        await client.CollectOkAsync(owner, may.Id(), Monthly, factory.Today());
        if (reversed)
        {
            await client.ReverseOkAsync(owner, may.Id(), "Banka iadesi");
        }

        var before = await EndStateAsync(tenant);

        using (
            var response = await client.EndJobAsync(
                owner,
                opened.JobId(),
                "2027-03",
                opened.Version()
            )
        )
        {
            (
                await response.ShouldBeProblemAsync(
                    HttpStatusCode.BadRequest,
                    "request.validation_failed"
                )
            )
                .FieldErrors()
                .ShouldBe([
                    ("endPeriod", "Son ay tahsil edilmiş son aydan (Mayıs 2027) önce olamaz."),
                ]);
        }

        (await EndStateAsync(tenant)).ShouldBe(before);
        await ShouldHoldSumAsync(tenant, quote, 14);

        // A-3: tahsilat (ve geri alma) işin sürümünü değiştirmez.
        (await client.JobOkAsync(owner, quote.Id())).Version().ShouldBe(opened.Version());
    }

    [Fact]
    public async Task EndJob_CollectionRace_Conflict()
    {
        var (client, tenant, owner, quote) = await OctoberJobAsync("Sonlandırma Tahsil Yarışı");
        var opened = await client.JobOkAsync(owner, quote.Id());
        var may = opened.JobLines().Single(l => l.Text("period") == "2027-05");

        // Sonlandırma işi ve satırları okuduktan sonra, kaydetmeden önce Mayıs 2027 ayrı istekte tahsil edilir (commit).
        await using (
            var racing = WithBeforeEndSave(async () =>
                await client.CollectOkAsync(owner, may.Id(), Monthly, factory.Today())
            )
        )
        {
            using var racingClient = racing.CreateClient();
            var token = await racingClient.TokenForAsync(factory, tenant);
            using var response = await racingClient.EndJobAsync(
                token,
                opened.JobId(),
                "2027-03",
                opened.Version()
            );
            (
                await response.ShouldBeProblemAsync(
                    HttpStatusCode.Conflict,
                    "job.concurrency_conflict"
                )
            )
                .Text("title")
                .ShouldBe("Bu iş siz işlem yaparken değişti. İş sonlandırılmadı.");
        }

        // Tahsil edilen satır ve tahsilatı silinmedi; iş sonlandırılmadı; Σ satır = sözleşme.
        var stored = await ShouldHoldSumAsync(tenant, quote, 14);
        stored.EndedPeriod.ShouldBeNull();
        var line = (await factory.LinesOfJobAsync(tenant, opened.JobId())).Single(l =>
            l.Id == may.Id()
        );
        (line.Status, line.Amount, line.CollectedDate).ShouldBe(
            (RevenueLineStatus.Collected, 45_000m, (DateOnly?)factory.Today())
        );
        (await factory.LineEventsAsync(tenant, may.Id()))
            .Select(e => e.Type)
            .ShouldBe([EventLogType.Collected]);
        (await factory.JobEventsAsync(tenant, opened.JobId())).ShouldBeEmpty();
    }

    [Fact]
    public async Task JobEndPreview_Figures()
    {
        var (client, tenant, owner, quote) = await OctoberJobAsync("Sonlandırma Önizleme");
        var finance = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, "Finans", UserRole.Finance)
        );
        var job = await client.JobOkAsync(owner, quote.Id());
        await CollectAsync(client, owner, job, "2026-10", "2026-11");

        foreach (var token in new[] { owner, finance })
        {
            var march = await client.PreviewEndOkAsync(token, job.JobId(), "2027-03");
            Figures(march)
                .ShouldBe(
                    ("2027-03", "2026-11", "2027-11", 8, "360000.00", 6, "270000.00", 2, "90000.00")
                );
        }

        // Son ay değişince güncellenir.
        Figures(await client.PreviewEndOkAsync(owner, job.JobId(), "2027-06"))
            .ShouldBe(
                ("2027-06", "2026-11", "2027-11", 5, "225000.00", 9, "405000.00", 2, "90000.00")
            );
        Figures(await client.PreviewEndOkAsync(owner, job.JobId(), "2027-11"))
            .ShouldBe(("2027-11", "2026-11", "2027-11", 0, "0.00", 14, "630000.00", 2, "90000.00"));

        // Kısmi tahsilatla bölünmüş satır ayrı satırdır; tutarlar kuruşuyla.
        var december = (await client.JobOkAsync(owner, quote.Id()))
            .JobLines()
            .Single(l => l.Text("period") == "2026-12");
        await client.CollectOkAsync(owner, december.Id(), "20.000,50", factory.Today());
        Figures(await client.PreviewEndOkAsync(owner, job.JobId(), "2026-12"))
            .ShouldBe(
                ("2026-12", "2026-12", "2027-11", 11, "495000.00", 4, "135000.00", 3, "110000.50")
            );
    }

    [Fact]
    public async Task JobEndPreview_WritesNothing()
    {
        var (client, tenant, owner, quote) = await OctoberJobAsync("Sonlandırma Önizleme Yazmaz");
        var job = await client.JobOkAsync(owner, quote.Id());
        await CollectAsync(client, owner, job, "2026-10");
        job = await client.JobOkAsync(owner, quote.Id());
        var before = await EndStateAsync(tenant);

        foreach (var period in new[] { "2026-10", "2027-03", "2027-11" })
        {
            await client.PreviewEndOkAsync(owner, job.JobId(), period);
        }

        foreach (var period in new[] { "2026-09", "2027-12", "x" })
        {
            using var response = await client.PreviewEndAsync(owner, job.JobId(), period);
            await response.ShouldBeProblemAsync(
                HttpStatusCode.BadRequest,
                "request.validation_failed"
            );
        }

        (await EndStateAsync(tenant)).ShouldBe(before);
        var read = await client.JobOkAsync(owner, quote.Id());
        read.Version().ShouldBe(job.Version());
        read.Has("endedPeriod").ShouldBeFalse();
    }

    [Fact]
    public async Task EndJob_March2027_SixLines()
    {
        var (client, tenant, owner, quote) = await OctoberJobAsync("Sonlandırma Mart");
        var financeUser = await factory.AddUserAsync(tenant, "Derya Akın", UserRole.Finance);
        var finance = await client.TokenForAsync(factory, financeUser);
        var job = await client.JobOkAsync(owner, quote.Id());
        job.JobLines().Length.ShouldBe(14);
        job.Text("contractAmount").ShouldBe("630000.00");
        await CollectAsync(client, owner, job, "2026-10", "2026-11");
        var beforeLines = await factory.LinesOfJobAsync(tenant, job.JobId());
        job = await client.JobOkAsync(finance, quote.Id());

        var ended = await client.EndJobOkAsync(finance, job, "2027-03");

        ended.Text("status").ShouldBe("active");
        ended.Text("contractAmount").ShouldBe("270000.00");
        ended.Text("monthlyAmount").ShouldBe("45000.00");
        ended.Text("endedPeriod").ShouldBe("2027-03");
        ended.Text("endedOn").ShouldBe(factory.Today().Iso());
        ended.Text("endedBy").ShouldBe("Derya Akın");
        ended.Has("closedOn").ShouldBeFalse();
        ended
            .JobLines()
            .Select(l => l.Text("period"))
            .ShouldBe(["2026-10", "2026-11", "2026-12", "2027-01", "2027-02", "2027-03"]);
        ended.LineSummary().ShouldBe((2, "90000.00", 4, "180000.00"));
        (await client.JobOkAsync(owner, quote.Id())).GetRawText().ShouldBe(ended.GetRawText());

        // Kalan ve tahsil edilmiş satırlar değişmez; Σ satır = sözleşme.
        var stored = await ShouldHoldSumAsync(tenant, quote, 6);
        stored.ContractAmount.ShouldBe(270_000m);
        stored.EndedBy.ShouldBe(financeUser.UserId);
        var kept = beforeLines.Where(l => l.Period <= new Period(2027, 3)).ToList();
        stored
            .Lines.OrderBy(l => l.Period)
            .Select(l => (l.Id, l.Amount, l.Status, l.Version, l.CollectedDate))
            .ShouldBe(kept.Select(l => (l.Id, l.Amount, l.Status, l.Version, l.CollectedDate)));

        // Kalan satırın ayrıntısı ve Geçmiş'i okunur; sonlandırma satır olayı değildir (teklif Geçmiş'inde görünür).
        var detail = await client.LineOkAsync(owner, ended.JobLines()[0].Id());
        detail.Text("status").ShouldBe("collected");
        detail
            .GetProperty("events")
            .EnumerateArray()
            .Select(e => e.Text("type"))
            .ShouldBe(["collected"]);

        // Son ay son satırın dönemiyse satır silinmez, sözleşme değişmez; iş yine sonlandırılır.
        var (otherQuote, otherJob) = await NewOctoberJobAsync(client, tenant, owner, "Son satır");
        var last = await client.EndJobOkAsync(owner, otherJob, "2027-11");
        last.JobLines().Length.ShouldBe(14);
        last.Text("contractAmount").ShouldBe("630000.00");
        last.Text("endedPeriod").ShouldBe("2027-11");
        await ShouldHoldSumAsync(tenant, otherQuote, 14);
    }

    [Fact]
    public async Task EndJob_ThenNotExtended()
    {
        var (client, tenant, owner, quote) = await OctoberJobAsync("Sonlandırma Uzamaz");
        var job = await client.JobOkAsync(owner, quote.Id());
        await client.EndJobOkAsync(owner, job, "2027-03");
        var logged = FailureLogs();

        // Sonraki aylarda (iş, karne, gelir planı okumaları) plan uzamaz; uzatma denenmez, hata loglanmaz.
        foreach (
            var instant in new[]
            {
                Istanbul(2027, 1, 1, 0, 0, 1),
                Istanbul(2027, 6, 15, 9, 0, 0),
                Istanbul(2028, 2, 1, 9, 0, 0),
            }
        )
        {
            await using var app = factory.AtInstant(instant);
            using var appClient = app.CreateClient();
            var token = await appClient.TokenForAsync(factory, tenant);
            await appClient.ScorecardOkAsync(token);
            await appClient.ListLinesOkAsync(token);
            var read = await appClient.JobOkAsync(token, quote.Id());
            read.JobLines().Select(l => l.Text("period")).Last().ShouldBe("2027-03");
            read.Text("contractAmount").ShouldBe("270000.00");
            await ShouldHoldSumAsync(tenant, quote, 6);
        }

        FailureLogs().ShouldBe(logged);
    }

    [Fact]
    public async Task EndJob_ThenCompleteWhenAllCollected()
    {
        var (client, tenant, owner, quote) = await OctoberJobAsync("Sonlandırma Tamamlama");
        var job = await client.JobOkAsync(owner, quote.Id());
        await CollectAsync(client, owner, job, "2026-10", "2026-11");
        job = await client.EndJobOkAsync(
            owner,
            await client.JobOkAsync(owner, quote.Id()),
            "2027-03"
        );

        // Tahsil bekleyen satır varken 0031 kuralıyla reddedilir (süresiz kuralı değil).
        var before = await EndStateAsync(tenant);
        using (
            var response = await client.CompleteJobAsync(
                owner,
                job.JobId(),
                JobRequests.CompleteBody(job.Version())
            )
        )
        {
            await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, "job.has_open_lines");
        }

        (await EndStateAsync(tenant)).ShouldBe(before);

        // Kalan satırlar tahsil edilince TAMAMLANDI yapılabilir.
        job = await client.CollectAllAsync(factory, owner, quote, job);
        var completed = await client.CompleteJobOkAsync(owner, job);
        completed.Text("status").ShouldBe("completed");
        completed.Text("endedPeriod").ShouldBe("2027-03");
        completed.LineSummary().ShouldBe((6, "270000.00", 0, "0.00"));

        // Sonlandırılmış iş İPTAL de edilebilir.
        var (_, other) = await NewOctoberJobAsync(client, tenant, owner, "İptal");
        var ended = await client.EndJobOkAsync(owner, other, "2027-01");
        var cancelled = await client.CancelJobOkAsync(owner, ended, "Müşteri vazgeçti.");
        cancelled.Text("status").ShouldBe("cancelled");
        cancelled.JobLines().ShouldAllBe(l => l.Text("status") == "cancelled");
    }

    [Fact]
    public async Task EndJob_Twice_Rejected()
    {
        var (client, tenant, owner, quote) = await OctoberJobAsync("Sonlandırma İki Kez");
        var job = await client.JobOkAsync(owner, quote.Id());
        var ended = await client.EndJobOkAsync(owner, job, "2027-06");
        var before = await EndStateAsync(tenant);

        foreach (var period in new[] { "2027-03", "2027-06", "2027-11" })
        {
            using var response = await client.EndJobAsync(
                owner,
                job.JobId(),
                period,
                ended.Version()
            );
            (await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, "job.cannot_end"))
                .Text("title")
                .ShouldBe(CannotEnd);
        }

        (await EndStateAsync(tenant)).ShouldBe(before);
        (await client.JobOkAsync(owner, quote.Id())).Text("endedPeriod").ShouldBe("2027-06");
        (await factory.JobEventsAsync(tenant, job.JobId())).Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("before-save")]
    [InlineData("after-save")]
    [InlineData("flag-rejected")]
    public async Task EndJob_Fails_NothingWritten(string failure)
    {
        var (client, tenant, owner, quote) = await OctoberJobAsync($"Sonlandırma Hata {failure}");
        var job = await client.JobOkAsync(owner, quote.Id());
        await CollectAsync(client, owner, job, "2026-10");
        job = await client.JobOkAsync(owner, quote.Id());
        var before = await EndStateAsync(tenant);

        await using (var failing = WithFailingEnd(failure))
        {
            using var failingClient = failing.CreateClient();
            var token = await failingClient.TokenForAsync(factory, tenant);
            using var response = await failingClient.EndJobAsync(
                token,
                job.JobId(),
                "2027-03",
                job.Version()
            );
            await response.ShouldBeProblemAsync(HttpStatusCode.InternalServerError, "server.error");
        }

        // Satır silme, sözleşme düşüşü, işaret ve olaydan hiçbiri yazılmadı.
        (await EndStateAsync(tenant)).ShouldBe(before);
        await ShouldHoldSumAsync(tenant, quote, 14);
        (await factory.JobEventsAsync(tenant, job.JobId())).ShouldBeEmpty();

        // Yazılabildiğinde aynı sonlandırma uygulanır.
        (await client.EndJobOkAsync(owner, job, "2027-03")).JobLines().Length.ShouldBe(6);
    }

    [Fact]
    public async Task EndJob_StaleVersion_Conflict()
    {
        var (client, tenant, owner, quote) = await OctoberJobAsync("Sonlandırma Sürüm");
        var opened = await client.JobOkAsync(owner, quote.Id());

        // Diyalog açıldıktan sonra ay değişti: istek önce planı uzatır (0033), açılan sürüm eskir → 409, sonlandırılmaz.
        await using (var january = factory.AtInstant(Istanbul(2027, 1, 4, 9, 0, 0)))
        {
            using var januaryClient = january.CreateClient();
            var token = await januaryClient.TokenForAsync(factory, tenant);
            using (
                var response = await januaryClient.EndJobAsync(
                    token,
                    opened.JobId(),
                    "2027-03",
                    opened.Version()
                )
            )
            {
                (
                    await response.ShouldBeProblemAsync(
                        HttpStatusCode.Conflict,
                        "job.concurrency_conflict"
                    )
                )
                    .Text("title")
                    .ShouldBe("Bu iş siz işlem yaparken değişti. İş sonlandırılmadı.");
            }

            // Uzatma geçerlidir (15 satır); sonlandırma yazılmadı.
            var stored = await ShouldHoldSumAsync(tenant, quote, 15);
            stored.EndedPeriod.ShouldBeNull();
            (await factory.JobEventsAsync(tenant, opened.JobId())).ShouldBeEmpty();

            // "İşi yeniden aç": güncel sürümle sonlandırma uygulanır.
            var reopened = await januaryClient.JobOkAsync(token, quote.Id());
            var ended = await januaryClient.EndJobOkAsync(token, reopened, "2027-03");
            ended.JobLines().Length.ShouldBe(6);
            ended.Text("endedOn").ShouldBe("2027-01-04");
        }

        // Eski sürümle ikinci deneme: iş artık sonlandırılmış (uygunluk sürümden önce denetlenir).
        var before = await EndStateAsync(tenant);
        using (
            var stale = await client.EndJobAsync(owner, opened.JobId(), "2027-04", opened.Version())
        )
        {
            await stale.ShouldBeProblemAsync(HttpStatusCode.Conflict, "job.cannot_end");
        }

        (await EndStateAsync(tenant)).ShouldBe(before);
    }

    [Fact]
    public async Task EndJob_ConcurrentReads_SumHolds()
    {
        var (_, tenant, _, quote) = await OctoberJobAsync("Sonlandırma Eşzamanlı");
        var logged = FailureLogs();
        await using var march = factory.AtInstant(Istanbul(2027, 3, 5, 9, 0, 0));
        using var client = march.CreateClient();
        var owner = await client.TokenForAsync(factory, tenant);
        var december = (await factory.JobsForQuoteAsync(tenant, quote.Id())).Single();

        // Ay değişmiş: sonlandırma, paralel okumaların (ve kendi isteğinin) uzatmasıyla yarışır. Uzatma her dönemi bir
        // kez ekler; açılan (Aralık) sürüm eskidiği için sonlandırma uygulanmaz.
        var first = await RaceAsync(
            client,
            owner,
            quote,
            client.EndJobAsync(owner, december.Id, "2027-06", december.Version)
        );
        (await first.ShouldBeProblemAsync(HttpStatusCode.Conflict, "job.concurrency_conflict"))
            .Text("title")
            .ShouldBe("Bu iş siz işlem yaparken değişti. İş sonlandırılmadı.");
        first.Dispose();
        (await ShouldHoldSumAsync(tenant, quote, 17)).EndedPeriod.ShouldBeNull();

        // Güncel sürümle sonlandırma paralel okumalarla: son aydan sonra satır kalmaz, Σ = sözleşme.
        var opened = await client.JobOkAsync(owner, quote.Id());
        using (
            var second = await RaceAsync(
                client,
                owner,
                quote,
                client.EndJobAsync(owner, opened.JobId(), "2027-06", opened.Version())
            )
        )
        {
            second.StatusCode.ShouldBe(HttpStatusCode.OK, await second.Content.ReadAsStringAsync());
        }

        var stored = await ShouldHoldSumAsync(tenant, quote, 9);
        stored.ContractAmount.ShouldBe(405_000m);
        stored.Lines.Max(l => l.Period).ShouldBe(new Period(2027, 6));

        // Sonraki ay paralel okumalar uzatmaz.
        await using (var may = factory.AtInstant(Istanbul(2027, 5, 2, 9, 0, 0)))
        {
            using var mayClient = may.CreateClient();
            var token = await mayClient.TokenForAsync(factory, tenant);
            var reads = Enumerable
                .Range(0, 8)
                .Select(i =>
                    i % 2 == 0
                        ? mayClient.GetJobAsync(token, quote.Id())
                        : mayClient.ListLinesAsync(token)
                );
            foreach (var response in await Task.WhenAll(reads))
            {
                using (response)
                {
                    response.StatusCode.ShouldBe(HttpStatusCode.OK);
                }
            }
        }

        await ShouldHoldSumAsync(tenant, quote, 9);
        FailureLogs().ShouldBe(logged);
    }

    [Fact]
    public async Task EndJob_EventRow()
    {
        var (client, tenant, owner, quote) = await OctoberJobAsync("Sonlandırma Olay");
        var job = await client.JobOkAsync(owner, quote.Id());
        await CollectAsync(client, owner, job, "2026-10", "2026-11");
        var events = (await factory.TenantStateAsync(tenant)).Events;

        await client.EndJobOkAsync(owner, await client.JobOkAsync(owner, quote.Id()), "2027-03");

        (await factory.TenantStateAsync(tenant)).Events.ShouldBe(events + 1);
        var ended = (await factory.JobEventsAsync(tenant, job.JobId())).Single();
        ended.Type.ShouldBe(EventLogType.JobEnded);
        ended.EntityType.ShouldBe(EventLogEntry.JobEntityType);
        ended.EntityId.ShouldBe(job.JobId());
        ended.RelatedEntityId.ShouldBe(quote.Id());
        ended.JobNumber.ShouldBe("İŞ-001");
        ended.EndPeriod.ShouldBe(new Period(2027, 3));
        ended.ItemCount.ShouldBe(8);
        ended.Amount.ShouldBe(360_000m);
        ended.UserId.ShouldBe(tenant.UserId);
        ended.FromJobStatus.ShouldBeNull();
        ended.ToJobStatus.ShouldBeNull();

        // Olay kaydı güncellenemez ve silinemez (salt ekleme koruyucusu ve tetikleyici).
        foreach (var change in new[] { "modify", "remove" })
        {
            await factory.WithTenantDbAsync(tenant, async db =>
            {
                var row = await db.EventLog.SingleAsync(e => e.Id == ended.Id);
                if (change == "modify")
                {
                    db.Entry(row).Property(e => e.ItemCount).CurrentValue = 1;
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
            var rows = db.EventLog.Where(e => e.Id == ended.Id);
            (
                await Should.ThrowAsync<PostgresException>(() =>
                    rows.ExecuteUpdateAsync(setters =>
                        setters.SetProperty(e => e.EndPeriod, new Period(2027, 4))
                    )
                )
            ).SqlState.ShouldBe("P0001");
            (
                await Should.ThrowAsync<PostgresException>(() => rows.ExecuteDeleteAsync())
            ).SqlState.ShouldBe("P0001");
        });
        var after = (await factory.JobEventsAsync(tenant, job.JobId())).Single();
        (after.Id, after.EndPeriod, after.ItemCount, after.Amount).ShouldBe(
            (ended.Id, (Period?)new Period(2027, 3), (int?)8, (decimal?)360_000m)
        );
    }

    [Fact]
    public async Task EndJob_History()
    {
        var (client, tenant, owner, quote) = await OctoberJobAsync("Sonlandırma Geçmiş");
        var viewer = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, "Okur", UserRole.Viewer)
        );
        var job = await client.JobOkAsync(owner, quote.Id());

        await client.EndJobOkAsync(owner, job, "2027-03");

        foreach (var token in new[] { owner, viewer })
        {
            var history = await client.HistoryOkAsync(token, quote.Id());
            var ended = history[^1];
            ended.Text("type").ShouldBe("job_ended");
            ended.Text("jobNumber").ShouldBe("İŞ-001");
            ended.Text("endPeriod").ShouldBe("2027-03");
            ended.Text("userName").ShouldBe(tenant.UserName);
            ended.Text("toStatus").ShouldBe("won");
            history[^2].Text("type").ShouldBe("won");
            history.Take(history.Length - 1).ShouldAllBe(e => !e.Has("endPeriod"));
        }
    }

    [Fact]
    public async Task EndJob_Totals_ProjectionAndOverdue()
    {
        var (client, tenant, owner, customer) = await TenantAsync("Sonlandırma Toplam");
        var (quoteA, jobA) = await NewOctoberJobAsync(client, tenant, owner, "A", customer);
        var (quoteB, jobB) = await NewOctoberJobAsync(client, tenant, owner, "B", customer);
        await CollectAsync(client, owner, jobA, "2026-10");
        await CollectAsync(client, owner, jobB, "2026-10");

        var before = await client.ScorecardOkAsync(owner);
        before.OverdueCard().Text("overdueWhole").ShouldBe("90000");
        before
            .Projection()
            .Select(m => m.Text("plannedWhole"))
            .ShouldBe(["90000", "90000", "90000"]);
        var actual = before.ChartMonth("2026-12").Text("actualWhole");
        actual.ShouldBe("90000");
        var summary = await client.CollectionSummaryOkAsync(owner);
        (summary.Text("pendingWhole"), summary.GetProperty("pendingCount").GetInt32()).ShouldBe(
            ("1080000", 24)
        );
        (summary.Text("overdueWhole"), summary.GetProperty("overdueCount").GetInt32()).ShouldBe(
            ("90000", 2)
        );

        // A: Ocak 2027'de biter (Şubat ve sonrası düşer); B: geçmiş ay Ekim 2026'da biter (GECİKTİ Kasım da düşer).
        await client.EndJobOkAsync(owner, await client.JobOkAsync(owner, quoteA.Id()), "2027-01");
        await client.EndJobOkAsync(owner, await client.JobOkAsync(owner, quoteB.Id()), "2026-10");

        var after = await client.ScorecardOkAsync(owner);
        after.OverdueCard().Text("overdueWhole").ShouldBe("45000");
        after.Projection().Periods().ShouldBe(["2027-01", "2027-02", "2027-03"]);
        after.Projection().Select(m => m.Text("plannedWhole")).ShouldBe(["45000", "0", "0"]);
        after.ChartMonth("2026-12").Text("actualWhole").ShouldBe(actual);
        summary = await client.CollectionSummaryOkAsync(owner);
        (summary.Text("pendingWhole"), summary.GetProperty("pendingCount").GetInt32()).ShouldBe(
            ("90000", 2)
        );
        (summary.Text("overdueWhole"), summary.GetProperty("overdueCount").GetInt32()).ShouldBe(
            ("45000", 1)
        );
        summary.Text("collectedWhole").ShouldBe("90000");
        await ShouldHoldSumAsync(tenant, quoteA, 4);
        await ShouldHoldSumAsync(tenant, quoteB, 1);
    }

    [Fact]
    public async Task EndJob_NoPastMonthFlag()
    {
        var (client, tenant, owner, quote) = await OctoberJobAsync("Sonlandırma İşaret");
        var job = await client.JobOkAsync(owner, quote.Id());
        await CollectAsync(client, owner, job, "2026-10");
        var before = await client.ScorecardOkAsync(owner);
        before.FlaggedPeriods().ShouldBeEmpty();

        // Geçmiş ay son ayla GECİKTİ satır da silinir; gerçekleşme ve "geçmiş ay değişti" işareti değişmez.
        await client.EndJobOkAsync(owner, await client.JobOkAsync(owner, quote.Id()), "2026-10");

        var after = await client.ScorecardOkAsync(owner);
        after.FlaggedPeriods().ShouldBeEmpty();
        after
            .ChartMonths()
            .Select(m => (m.Text("period"), m.Text("actualWhole")))
            .ShouldBe(before.ChartMonths().Select(m => (m.Text("period"), m.Text("actualWhole"))));
        var corrections = 0;
        await factory.WithTenantDbAsync(tenant, async db =>
            corrections = await db.EventLog.CountAsync(e => e.PastMonthCorrection == true)
        );
        corrections.ShouldBe(0);
        (await factory.JobEventsAsync(tenant, job.JobId()))
            .Single()
            .PastMonthCorrection.ShouldBeNull();
    }

    [Fact]
    public async Task EndJob_OtherTenant_NotFound()
    {
        using var client = factory.CreateClient();
        var (bQuote, bJob) = await TenantBJobAsync(client);
        var bBefore = await EndStateAsync(factory.TenantB);
        var aBefore = await EndStateAsync(factory.TenantA);
        var tenantA = await client.TokenForAsync(factory, factory.TenantA);
        var notFound = await (
            await client.EndJobAsync(tenantA, Guid.CreateVersion7(), "2027-03", 1)
        ).NotFoundBodyAsync();

        (
            await (
                await client.EndJobAsync(tenantA, bJob.JobId(), "2027-03", bJob.Version())
            ).NotFoundBodyAsync()
        ).ShouldBe(notFound);

        (await EndStateAsync(factory.TenantB)).ShouldBe(bBefore);
        (await EndStateAsync(factory.TenantA)).ShouldBe(aBefore);
        var tenantB = await client.TokenForAsync(factory, factory.TenantB);
        (await client.JobOkAsync(tenantB, bQuote.Id())).Has("endedPeriod").ShouldBeFalse();
    }

    [Fact]
    public async Task JobEndPreview_OtherTenant_NotFound()
    {
        using var client = factory.CreateClient();
        var (_, bJob) = await TenantBJobAsync(client);
        var bBefore = await EndStateAsync(factory.TenantB);
        var tenantA = await client.TokenForAsync(factory, factory.TenantA);
        var notFound = await (
            await client.PreviewEndAsync(tenantA, Guid.CreateVersion7(), "2027-03")
        ).NotFoundBodyAsync();

        (
            await (
                await client.PreviewEndAsync(tenantA, bJob.JobId(), "2027-03")
            ).NotFoundBodyAsync()
        ).ShouldBe(notFound);

        (await EndStateAsync(factory.TenantB)).ShouldBe(bBefore);
    }

    [Fact]
    public async Task EndJob_Anonymous_Unauthorized()
    {
        var (client, tenant, owner, quote) = await OctoberJobAsync("Sonlandırma Oturumsuz");
        var job = await client.JobOkAsync(owner, quote.Id());
        var before = await EndStateAsync(tenant);

        using (var response = await client.EndJobAsync(null, job.JobId(), "2027-03", job.Version()))
        {
            await response.ShouldBeProblemAsync(
                HttpStatusCode.Unauthorized,
                "auth.unauthenticated"
            );
        }

        using (var preview = await client.PreviewEndAsync(null, job.JobId(), "2027-03"))
        {
            await preview.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
        }

        (await EndStateAsync(tenant)).ShouldBe(before);
    }

    private static (string, string, string, int, string, int, string, int, string) Figures(
        JsonElement preview
    ) =>
        (
            preview.Text("endPeriod"),
            preview.Text("earliestPeriod"),
            preview.Text("latestPeriod"),
            preview.GetProperty("removedCount").GetInt32(),
            preview.Text("removedAmount"),
            preview.GetProperty("remainingCount").GetInt32(),
            preview.Text("newContractAmount"),
            preview.GetProperty("collectedCount").GetInt32(),
            preview.Text("collectedAmount")
        );

    /// <summary>Son ay hem önizlemede hem sonlandırmada aynı alan hatasıyla reddedilir; hiçbir şey yazılmaz.</summary>
    private async Task ShouldRejectPeriodAsync(
        HttpClient client,
        TestTenant tenant,
        string owner,
        JsonElement job,
        string period,
        string message
    )
    {
        var before = await EndStateAsync(tenant);
        using (var preview = await client.PreviewEndAsync(owner, job.JobId(), period))
        {
            (
                await preview.ShouldBeProblemAsync(
                    HttpStatusCode.BadRequest,
                    "request.validation_failed"
                )
            )
                .FieldErrors()
                .ShouldBe([("endPeriod", message)]);
        }

        using (var response = await client.EndJobAsync(owner, job.JobId(), period, job.Version()))
        {
            (
                await response.ShouldBeProblemAsync(
                    HttpStatusCode.BadRequest,
                    "request.validation_failed"
                )
            )
                .FieldErrors()
                .ShouldBe([("endPeriod", message)]);
        }

        (await EndStateAsync(tenant)).ShouldBe(before);
    }

    /// <summary>Sonlandırmayı 8 paralel okumayla (iş, karne, gelir planı) birlikte gönderir; sonlandırmanın yanıtı.</summary>
    private static async Task<HttpResponseMessage> RaceAsync(
        HttpClient client,
        string owner,
        JsonElement quote,
        Task<HttpResponseMessage> end
    )
    {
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
        foreach (var response in await Task.WhenAll(reads))
        {
            using (response)
            {
                response.StatusCode.ShouldBe(
                    HttpStatusCode.OK,
                    await response.Content.ReadAsStringAsync()
                );
            }
        }

        return await end;
    }

    private async Task CollectAsync(
        HttpClient client,
        string owner,
        JsonElement job,
        params string[] periods
    )
    {
        foreach (var period in periods)
        {
            var line = job.JobLines().Single(l => l.Text("period") == period);
            await client.CollectOkAsync(owner, line.Id(), Monthly, factory.Today());
        }
    }

    private int FailureLogs() =>
        factory.CapturedLogs.Count(l =>
            l.Contains("Süresiz plan uzatılamadı", StringComparison.Ordinal)
        );

    /// <summary>
    /// "Hiçbir şey yazılmadı": kurumun işleri (durum, sözleşme, sonlandırma ve kapanış alanları, sürüm), satırları ve
    /// olay sayısı (<see cref="CollectionRequests.CollectionStateAsync"/>) ve geri alma kayıtları tek metinde.
    /// </summary>
    private async Task<string> EndStateAsync(TestTenant tenant)
    {
        var jobs = string.Empty;
        var reversals = 0;
        await factory.WithTenantDbAsync(tenant, async db =>
        {
            var rows = await db.Jobs.AsNoTracking().OrderBy(j => j.Id).ToListAsync();
            jobs = string.Join(
                '\n',
                rows.Select(j =>
                    string.Join(
                        '|',
                        j.Id,
                        j.Status,
                        j.ContractAmount.ToString(CultureInfo.InvariantCulture),
                        j.EndedPeriod,
                        j.EndedOn,
                        j.EndedBy,
                        j.ClosedOn,
                        j.ClosedBy,
                        j.Version
                    )
                )
            );
            reversals = await db.CollectionReversals.CountAsync();
        });
        return $"{jobs}\n{await factory.CollectionStateAsync(tenant)}\ngeri alma: {reversals}";
    }

    /// <summary>Saklanan iş: satır sayısı, Σ satır = sözleşme (BR-6); son aydan sonra satır yok.</summary>
    private async Task<Job> ShouldHoldSumAsync(TestTenant tenant, JsonElement quote, int lines)
    {
        var job = (await factory.JobsForQuoteAsync(tenant, quote.Id())).Single();
        job.Lines.Count.ShouldBe(lines);
        job.Lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);
        if (job.EndedPeriod is { } end)
        {
            job.Lines.ShouldAllBe(l => l.Period <= end);
        }

        return job;
    }

    /// <summary>Kendi kurumunda Ekim 2026 başlangıçlı, ₺45.000,00 bedelli süresiz iş: 14 satır (₺630.000,00).</summary>
    private async Task<(
        HttpClient Client,
        TestTenant Tenant,
        string Owner,
        JsonElement Quote
    )> OctoberJobAsync(string name)
    {
        var (client, tenant, owner, customer) = await TenantAsync(name);
        var quote = await OctoberQuoteAsync(client, owner, customer, name);
        await ShouldHoldSumAsync(tenant, quote, 14);
        return (client, tenant, owner, quote);
    }

    private async Task<(JsonElement Quote, JsonElement Job)> NewOctoberJobAsync(
        HttpClient client,
        TestTenant tenant,
        string owner,
        string subject,
        Guid? customer = null
    )
    {
        var customerId = customer
            ?? await client.CreateCustomerIdAsync(
                owner,
                $"{subject} {CustomerRequests.NewToken()}"
            );
        var quote = await OctoberQuoteAsync(client, owner, customerId, subject);
        await ShouldHoldSumAsync(tenant, quote, 14);
        return (quote, await client.JobOkAsync(owner, quote.Id()));
    }

    private async Task<JsonElement> OctoberQuoteAsync(
        HttpClient client,
        string owner,
        Guid customer,
        string subject
    )
    {
        factory.Today().Month().ShouldBe("2026-12");
        var sent = await client.SentAsync(owner, customer, subject, October, October, Monthly);
        await client.WinOkAsync(owner, sent, October, OpenEnded, null, "2026-10");
        return sent;
    }

    private async Task<(JsonElement Quote, JsonElement Job)> TenantBJobAsync(HttpClient client)
    {
        var tenantB = await client.TokenForAsync(factory, factory.TenantB);
        var customer = await client.CreateCustomerIdAsync(
            tenantB,
            $"Gizli B Sonlandırma {CustomerRequests.NewToken()}"
        );
        var quote = await OctoberQuoteAsync(client, tenantB, customer, "Gizli B");
        return (quote, await client.JobOkAsync(tenantB, quote.Id()));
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

    /// <summary>İş deposu <see cref="FailingEndJobRepository"/> ile sarılmış uygulama (paylaşılan saatle).</summary>
    private WebApplicationFactory<Program> WithFailingEnd(string failure) =>
        factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                var original = services.Last(d => d.ServiceType == typeof(IJobRepository));
                services.Remove(original);
                services.AddScoped<IJobRepository>(provider => new FailingEndJobRepository(
                    (IJobRepository)
                        ActivatorUtilities.CreateInstance(provider, original.ImplementationType!),
                    failure
                ));
            })
        );

    /// <summary>İş deposu <see cref="BeforeEndSaveJobRepository"/> ile sarılmış uygulama (paylaşılan saatle).</summary>
    private WebApplicationFactory<Program> WithBeforeEndSave(Func<Task> hook) =>
        factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                var original = services.Last(d => d.ServiceType == typeof(IJobRepository));
                services.Remove(original);
                var once = new BeforeSaveHook(hook);
                services.AddScoped<IJobRepository>(provider => new BeforeEndSaveJobRepository(
                    (IJobRepository)
                        ActivatorUtilities.CreateInstance(provider, original.ImplementationType!),
                    once
                ));
            })
        );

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

    /// <summary>
    /// Test-yalnız <see cref="IJobRepository"/> dekoratörü (sonlandırma kaydı): <c>before-save</c> kayıttan önce,
    /// <c>after-save</c> satır silme, iş ve olay yazıldıktan sonra (commit'ten önce) düşer; <c>flag-rejected</c>
    /// sonlandırma gününü boşaltır — <c>ck_jobs_ended_fields</c> (üçü birlikte) aynı kaydın tamamını reddeder.
    /// </summary>
    private sealed class FailingEndJobRepository(IJobRepository inner, string failure)
        : IJobRepository
    {
        public Task<Job> AddWithNextNumberAsync(
            Guid organizationId,
            Func<JobNumber, Job> create,
            CancellationToken cancellationToken
        ) => inner.AddWithNextNumberAsync(organizationId, create, cancellationToken);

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

        public async Task UpdateAsync(
            Job job,
            uint expectedVersion,
            CancellationToken cancellationToken
        )
        {
            switch (failure)
            {
                case "before-save":
                    throw new InvalidOperationException("Test: sonlandırma yazılamadı.");
                case "flag-rejected":
                    // Sonlandırma işaretinin bir alanı düşer: kısıt (üçü birlikte) aynı kaydın tamamını reddeder.
                    typeof(Job).GetProperty(nameof(Job.EndedOn))!.SetValue(job, null);
                    break;
            }

            await inner.UpdateAsync(job, expectedVersion, cancellationToken);
            if (failure == "after-save")
            {
                throw new InvalidOperationException("Test: sonlandırma yazıldıktan sonra düştü.");
            }
        }

        public Task<Period?> GetLastReversedPeriodAsync(
            Guid jobId,
            CancellationToken cancellationToken
        ) => inner.GetLastReversedPeriodAsync(jobId, cancellationToken);

        public Task<IReadOnlyList<Guid>> ListOpenEndedDueAsync(
            Period horizon,
            CancellationToken cancellationToken
        ) => inner.ListOpenEndedDueAsync(horizon, cancellationToken);

        public Task<Job?> LockOpenEndedForExtensionAsync(
            Guid jobId,
            CancellationToken cancellationToken
        ) => inner.LockOpenEndedForExtensionAsync(jobId, cancellationToken);

        public Task SaveOpenEndedExtensionAsync(Job job, CancellationToken cancellationToken) =>
            inner.SaveOpenEndedExtensionAsync(job, cancellationToken);

        public void Detach(Job job) => inner.Detach(job);
    }

    /// <summary>Bir kez çalışan kanca (yarış testi; uygulama boyunca paylaşılır).</summary>
    private sealed class BeforeSaveHook(Func<Task> hook)
    {
        private int _fired;

        public Task FireAsync() =>
            Interlocked.Exchange(ref _fired, 1) == 0 ? hook() : Task.CompletedTask;
    }

    /// <summary>
    /// Test-yalnız <see cref="IJobRepository"/> dekoratörü (review 0034 round 1 M-1; <c>HookedUserRepository</c>
    /// deseni): sonlandırma işi, satırları ve geri alınmış dönemi okuduktan SONRA, kaydetmeden önce kancayı bir kez
    /// çalıştırır — kanca ayrı istekte commit olan bir yazım yapar; yarış belirlenimli kurulur.
    /// </summary>
    private sealed class BeforeEndSaveJobRepository(IJobRepository inner, BeforeSaveHook hook)
        : IJobRepository
    {
        public Task<Job> AddWithNextNumberAsync(
            Guid organizationId,
            Func<JobNumber, Job> create,
            CancellationToken cancellationToken
        ) => inner.AddWithNextNumberAsync(organizationId, create, cancellationToken);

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

        public async Task UpdateAsync(
            Job job,
            uint expectedVersion,
            CancellationToken cancellationToken
        )
        {
            await hook.FireAsync();
            await inner.UpdateAsync(job, expectedVersion, cancellationToken);
        }

        public Task<Period?> GetLastReversedPeriodAsync(
            Guid jobId,
            CancellationToken cancellationToken
        ) => inner.GetLastReversedPeriodAsync(jobId, cancellationToken);

        public Task<IReadOnlyList<Guid>> ListOpenEndedDueAsync(
            Period horizon,
            CancellationToken cancellationToken
        ) => inner.ListOpenEndedDueAsync(horizon, cancellationToken);

        public Task<Job?> LockOpenEndedForExtensionAsync(
            Guid jobId,
            CancellationToken cancellationToken
        ) => inner.LockOpenEndedForExtensionAsync(jobId, cancellationToken);

        public Task SaveOpenEndedExtensionAsync(Job job, CancellationToken cancellationToken) =>
            inner.SaveOpenEndedExtensionAsync(job, cancellationToken);

        public void Detach(Job job) => inner.Detach(job);
    }
}

/// <summary>Spec 0034 uçları için istek yardımcıları: sonlandırma ve önizleme.</summary>
internal static class JobEndRequests
{
    public static Task<HttpResponseMessage> EndJobAsync(
        this HttpClient client,
        string? token,
        Guid jobId,
        string endPeriod,
        uint version
    ) =>
        client.SendAsync(
            HttpMethod.Post,
            $"{JobRequests.BasePath}/{jobId}/end",
            token,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["endPeriod"] = endPeriod,
                ["version"] = version,
            }
        );

    public static Task<HttpResponseMessage> PreviewEndAsync(
        this HttpClient client,
        string? token,
        Guid jobId,
        string endPeriod
    ) =>
        client.SendAsync(
            HttpMethod.Get,
            $"{JobRequests.BasePath}/{jobId}/end-preview?endPeriod={Uri.EscapeDataString(endPeriod)}",
            token
        );

    /// <summary>İşi güncel sürümüyle sonlandırır, 200 bekler ve işi döndürür.</summary>
    public static async Task<JsonElement> EndJobOkAsync(
        this HttpClient client,
        string token,
        JsonElement job,
        string endPeriod
    )
    {
        using var response = await client.EndJobAsync(token, job.JobId(), endPeriod, job.Version());
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    public static async Task<JsonElement> PreviewEndOkAsync(
        this HttpClient client,
        string token,
        Guid jobId,
        string endPeriod
    )
    {
        using var response = await client.PreviewEndAsync(token, jobId, endPeriod);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }
}
