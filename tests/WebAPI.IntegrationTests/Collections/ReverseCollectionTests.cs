using System.Net;
using System.Reflection;
using System.Text.Json;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyScorecard.WebAPI.IntegrationTests.Collections;

/// <summary>
/// Spec 0013 — AC-1 (bu ayın tahsilatı geri alınır; BEKLİYOR ya da GECİKTİ), AC-2 (bölünmüş satır
/// birleşmez), AC-3 (yeniden tahsil ve tekrar geri alma), AC-4 (gerçekleşme tahsilat tarihinin ayından
/// düşer; özet yenilenir), AC-5 (olay ve geri alma kaydı; metin olaya, loglara ve hata yanıtına girmez),
/// AC-6 (gerekçe sınırları), AC-7 (hep-ya-hiç, tahsil edilmemiş satır), AC-8 (eşzamanlılık). Her
/// senaryoda veritabanından Σ satır = sözleşme tutarı (plan R1). Bugün 2026-12-06 (İstanbul); işler
/// 2026-11-05'te kazanılır, satırlar Kasım'dan başlar.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ReverseCollectionTests(ApiFactory factory)
{
    private const string ReasonRequired = "Geri alma gerekçesini yazın.";
    private const string ReasonTooLong = "Gerekçe en fazla 500 karakter olabilir.";

    private static readonly DateOnly WonDate = new(2026, 11, 5);

    [Fact]
    public async Task ReverseCollection_ThisMonth_PendingOrOverdue()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Geri Alma Bu Ay"
        );
        var (_, job) = await client.WonJobAsync(
            owner,
            customer,
            "Bu Ay",
            WonDate,
            "1.250.000,50",
            3
        );
        var lines = job.JobLines();
        var today = factory.Today();
        var november = await client.CollectOkAsync(
            finance,
            lines[0].Id(),
            "416.666,83",
            today,
            "Havale notu"
        );
        var december = await client.CollectOkAsync(owner, lines[1].Id(), "416.666,83", today);

        // Önizleme sunucudan: ay tahsilat tarihinin ayı; geçmiş dönemli satır geri alınınca GECİKTİ · 6 g.
        var novemberPreview = november.GetProperty("reversalPreview");
        novemberPreview.Text("actualMonth").ShouldBe("2026-12");
        novemberPreview.GetProperty("pastMonth").GetBoolean().ShouldBeFalse();
        novemberPreview.GetProperty("overdueDaysAfter").GetInt32().ShouldBe(6);
        novemberPreview.Has("splitRemainderAmount").ShouldBeFalse();
        var decemberPreview = december.GetProperty("reversalPreview");
        decemberPreview.Text("actualMonth").ShouldBe("2026-12");
        decemberPreview.Has("overdueDaysAfter").ShouldBeFalse();
        (await client.LineOkAsync(owner, lines[2].Id())).Has("reversalPreview").ShouldBeFalse();

        // Sahip GECİKTİ'ye, Finans BEKLİYOR'a döndürür.
        var cases = new[]
        {
            (Session: owner, Line: november, Status: "overdue", OverdueDays: (int?)6),
            (Session: finance, Line: december, Status: "pending", OverdueDays: (int?)null),
        };
        foreach (var (session, line, status, overdueDays) in cases)
        {
            var reversed = await client.ReverseOkAsync(
                session,
                line.Id(),
                "Yanlış satıra girildi."
            );

            reversed.Text("status").ShouldBe(status);
            reversed.OptionalInt("overdueDays").ShouldBe(overdueDays);
            reversed.Text("amount").ShouldBe("416666.83");
            reversed.Text("period").ShouldBe(line.Text("period"));
            foreach (var cleared in new[] { "collectedDate", "note", "collectedBy", "collectedAt" })
            {
                reversed.Has(cleared).ShouldBeFalse(cleared);
            }

            reversed.Has("reversalPreview").ShouldBeFalse();
            reversed.Version().ShouldNotBe(line.Version());
            reversed
                .GetProperty("events")
                .EnumerateArray()
                .Select(e => (e.Text("type"), e.Text("amount"), e.OptionalText("reason")))
                .ShouldBe([
                    ("collected", "416666.83", null),
                    ("collection_reversed", "416666.83", "Yanlış satıra girildi."),
                ]);
            (await client.LineOkAsync(session, line.Id()))
                .GetRawText()
                .ShouldBe(reversed.GetRawText());
            await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
        }

        var stored = await factory.LinesOfJobAsync(tenant, job.JobId());
        stored.Count.ShouldBe(3);
        stored
            .Select(l => (l.Period.ToString(), l.Amount, l.Status))
            .ShouldBe([
                ("2026-11", 416_666.83m, RevenueLineStatus.Pending),
                ("2026-12", 416_666.83m, RevenueLineStatus.Pending),
                ("2027-01", 416_666.84m, RevenueLineStatus.Pending),
            ]);
        stored.ShouldAllBe(l =>
            l.CollectedDate == null
            && l.CollectedNote == null
            && l.CollectedBy == null
            && l.CollectedAt == null
        );
        (await client.ListLinesOkAsync(owner, "collected")).Total().ShouldBe(0);
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
    }

    /// <summary>
    /// Review round 1 F-1: önizlemedeki kalan satır tutarı bölme anındaki değil, kalan satırın bugünkü
    /// tutarıdır — kalan satır sonradan kısmi tahsil edilip yeniden bölündüyse diyalog var olan bir satırı
    /// adlandırır (spec 0013 Req 2).
    /// </summary>
    [Fact]
    public async Task ReverseCollection_SplitPreview_UsesRemainderCurrentAmount()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Geri Alma Güncel Kalan"
        );
        var (_, job) = await client.WonJobAsync(
            owner,
            customer,
            "Güncel kalan",
            WonDate,
            "1.250.000,50",
            3
        );
        var line = job.JobLines()[0];
        var today = factory.Today();

        await client.CollectOkAsync(finance, line.Id(), "250.000,00", today);
        var remainder = (await factory.LinesOfJobAsync(tenant, job.JobId()))[1];
        (await client.LineOkAsync(owner, line.Id()))
            .GetProperty("reversalPreview")
            .Text("splitRemainderAmount")
            .ShouldBe("166666.83");

        // Kalan satır 100.000,00 kısmi tahsil edilir: 100.000,00 TAHSİL EDİLDİ + 66.666,83 yeni BEKLİYOR.
        await client.CollectOkAsync(finance, remainder.Id, "100.000,00", today);
        (await factory.LinesOfJobAsync(tenant, job.JobId()))
            .Where(l => l.Period.ToString() == "2026-11")
            .Select(l => l.Amount)
            .ShouldBe([250_000m, 100_000m, 66_666.83m]);

        (await client.LineOkAsync(owner, line.Id()))
            .GetProperty("reversalPreview")
            .Text("splitRemainderAmount")
            .ShouldBe("100000.00");
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
    }

    /// <summary>
    /// Review round 1 F-2 (plan R5): "bugün" kurumun saat dilimiyle hesaplanır. 1 Aralık 00:30 İstanbul
    /// (UTC'de hâlâ 30 Kasım): Kasım tarihli tahsilatın geri alınması geçmiş ay düzeltmesidir, 1 Aralık
    /// tarihli tahsilatınki değildir — önizleme ve olay aynı sonucu verir.
    /// </summary>
    [Fact]
    public async Task ReverseCollection_MonthBoundary_IstanbulNotUtc()
    {
        using var setup = factory.CreateClient();
        var (tenant, owner, finance, customer) = await setup.CollectionTenantAsync(
            factory,
            "Geri Alma Ay Sınırı"
        );
        var (_, job) = await setup.WonJobAsync(
            owner,
            customer,
            "Ay sınırı",
            WonDate,
            "3.000,00",
            3
        );
        var november = job.JobLines()[0].Id();
        var december = job.JobLines()[1].Id();
        await setup.CollectOkAsync(finance, november, "1.000,00", new DateOnly(2026, 11, 20));
        await setup.CollectOkAsync(finance, december, "1.000,00", new DateOnly(2026, 12, 1));

        var instant = new DateTimeOffset(2026, 11, 30, 21, 30, 0, TimeSpan.Zero);
        await using var app = factory.AtInstant(instant);
        using var client = app.CreateClient();
        var session = await client.TokenForAsync(factory, tenant);

        var novemberPreview = (await client.LineOkAsync(session, november)).GetProperty(
            "reversalPreview"
        );
        novemberPreview.Text("actualMonth").ShouldBe("2026-11");
        novemberPreview.GetProperty("pastMonth").GetBoolean().ShouldBeTrue();
        var decemberPreview = (await client.LineOkAsync(session, december)).GetProperty(
            "reversalPreview"
        );
        decemberPreview.Text("actualMonth").ShouldBe("2026-12");
        decemberPreview.GetProperty("pastMonth").GetBoolean().ShouldBeFalse();

        await client.ReverseOkAsync(session, november, "Ay sınırı Kasım");
        await client.ReverseOkAsync(session, december, "Ay sınırı Aralık");
        (await factory.LineEventsAsync(tenant, november))
            .Single(e => e.Type == EventLogType.CollectionReversed)
            .PastMonthCorrection.ShouldBe(true);
        (await factory.LineEventsAsync(tenant, december))
            .Single(e => e.Type == EventLogType.CollectionReversed)
            .PastMonthCorrection.ShouldBe(false);
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
    }

    [Fact]
    public async Task ReverseCollection_SplitLine_RemainderUntouched()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Geri Alma Bölünmüş"
        );
        var (_, job) = await client.WonJobAsync(
            owner,
            customer,
            "Bölünmüş",
            WonDate,
            "1.250.000,50",
            3
        );
        var line = job.JobLines()[0];
        line.Text("amount").ShouldBe("416666.83");
        var today = factory.Today();

        var collected = await client.CollectOkAsync(finance, line.Id(), "250.000,00", today);
        collected.GetProperty("reversalPreview").Text("splitRemainderAmount").ShouldBe("166666.83");
        var remainder = (await factory.LinesOfJobAsync(tenant, job.JobId()))[1];
        remainder.Amount.ShouldBe(166_666.83m);
        var remainderBefore = await client.LineOkAsync(owner, remainder.Id);

        // Geri alınan satır 250.000,00 ile yeniden tahsil bekler; kalan satır birleşmez, değişmez.
        var reversed = await client.ReverseOkAsync(finance, line.Id(), "Tutar yanlış girildi");
        reversed.Text("amount").ShouldBe("250000.00");
        reversed.Text("status").ShouldBe("overdue");
        (await client.LineOkAsync(owner, remainder.Id))
            .GetRawText()
            .ShouldBe(remainderBefore.GetRawText());
        (await factory.LinesOfJobAsync(tenant, job.JobId()))
            .Select(l => (l.Id, l.Period.ToString(), l.Amount, l.Status))
            .ShouldBe([
                (line.Id(), "2026-11", 250_000m, RevenueLineStatus.Pending),
                (remainder.Id, "2026-11", 166_666.83m, RevenueLineStatus.Pending),
                (job.JobLines()[1].Id(), "2026-12", 416_666.83m, RevenueLineStatus.Pending),
                (job.JobLines()[2].Id(), "2027-01", 416_666.84m, RevenueLineStatus.Pending),
            ]);
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());

        // Kalan satır TAHSİL EDİLDİ iken de değişmez; kalan satırın tahsilatı tek başına geri alınır.
        (await client.CollectOkAsync(finance, remainder.Id, "166.666,83", today))
            .Has("reversalPreview")
            .ShouldBeTrue();
        await client.CollectOkAsync(finance, line.Id(), "250.000,00", today);
        var remainderCollected = await client.LineOkAsync(owner, remainder.Id);
        remainderCollected
            .GetProperty("reversalPreview")
            .Has("splitRemainderAmount")
            .ShouldBeFalse();
        await client.ReverseOkAsync(owner, line.Id(), "Yine yanlış");
        (await client.LineOkAsync(owner, remainder.Id))
            .GetRawText()
            .ShouldBe(remainderCollected.GetRawText());
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());

        await client.CollectOkAsync(finance, line.Id(), "250.000,00", today);
        var lineCollected = await client.LineOkAsync(owner, line.Id());
        var alone = await client.ReverseOkAsync(owner, remainder.Id, "Kalan satır yanlış");
        alone.Text("amount").ShouldBe("166666.83");
        alone.Text("status").ShouldBe("overdue");
        (await client.LineOkAsync(owner, line.Id()))
            .GetRawText()
            .ShouldBe(lineCollected.GetRawText());
        (await factory.LinesOfJobAsync(tenant, job.JobId()))
            .Select(l => (l.Amount, l.Status))
            .ShouldBe([
                (250_000m, RevenueLineStatus.Collected),
                (166_666.83m, RevenueLineStatus.Pending),
                (416_666.83m, RevenueLineStatus.Pending),
                (416_666.84m, RevenueLineStatus.Pending),
            ]);
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
    }

    [Fact]
    public async Task ReverseCollection_RecollectThenReverseAgain()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Yeniden Tahsil"
        );
        var (_, job) = await client.WonJobAsync(owner, customer, "Zincir", WonDate, "3.000", 3);
        var december = job.JobLines()[1];
        var today = factory.Today();

        await client.CollectOkAsync(finance, december.Id(), "1.000,00", today);
        await client.ReverseOkAsync(finance, december.Id(), "Birinci geri alma");
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());

        // Kısmi yeniden tahsil (satır yine bölünür), geri al, tam yeniden tahsil.
        var partial = await client.CollectOkAsync(owner, december.Id(), "400,00", today);
        partial.Text("amount").ShouldBe("400.00");
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
        await client.ReverseOkAsync(owner, december.Id(), "İkinci geri alma");
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
        var final = await client.CollectOkAsync(finance, december.Id(), "400,00", today);

        final.Text("status").ShouldBe("collected");
        final
            .GetProperty("events")
            .EnumerateArray()
            .Select(e => (e.Text("type"), e.Text("amount"), e.OptionalText("reason")))
            .ShouldBe([
                ("collected", "1000.00", null),
                ("collection_reversed", "1000.00", "Birinci geri alma"),
                ("collected", "400.00", null),
                ("split", "600.00", null),
                ("collection_reversed", "400.00", "İkinci geri alma"),
                ("collected", "400.00", null),
            ]);
        (await factory.LinesOfJobAsync(tenant, job.JobId()))
            .Select(l => (l.Period.ToString(), l.Amount, l.Status))
            .ShouldBe([
                ("2026-11", 1_000m, RevenueLineStatus.Pending),
                ("2026-12", 400m, RevenueLineStatus.Collected),
                ("2026-12", 600m, RevenueLineStatus.Pending),
                ("2027-01", 1_000m, RevenueLineStatus.Pending),
            ]);

        // Zincir sürer: üçüncü geri alma; her geri alma kendi kaydıyla (aynı saatte: sıra olaylardadır).
        await client.ReverseOkAsync(owner, december.Id(), "Üçüncü geri alma");
        (await factory.ReversalsAsync(tenant))
            .Select(r => (r.RevenueLineId, r.Amount, r.Reason))
            .ShouldBe(
                [
                    (december.Id(), 1_000m, "Birinci geri alma"),
                    (december.Id(), 400m, "İkinci geri alma"),
                    (december.Id(), 400m, "Üçüncü geri alma"),
                ],
                ignoreOrder: true
            );
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
    }

    [Fact]
    public async Task ReverseCollection_ActualDropsInCollectionMonth()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Gerçekleşme Düşer"
        );
        var (_, job) = await client.WonJobAsync(owner, customer, "Ay", WonDate, "285.000", 3);
        var lines = job.JobLines();
        lines.Select(l => l.Text("amount")).ShouldAllBe(a => a == "95000.00");

        // Kasım dönemli satır Aralık'ta, Aralık dönemli satır Kasım'da, Ocak satırı Aralık'ta tahsil edilir.
        await client.CollectOkAsync(finance, lines[0].Id(), "95.000,00", new DateOnly(2026, 12, 2));
        await client.CollectOkAsync(
            finance,
            lines[1].Id(),
            "95.000,00",
            new DateOnly(2026, 11, 20)
        );
        await client.CollectOkAsync(finance, lines[2].Id(), "95.000,00", new DateOnly(2026, 12, 3));
        await AssertActualAsync(
            client,
            owner,
            tenant,
            december: (190_000, 2),
            november: (95_000, 1)
        );

        // Aralık tarihli tahsilatın geri alınması Aralık'ı ₺95.000 düşürür; Kasım değişmez.
        var december = await client.LineOkAsync(owner, lines[0].Id());
        december.GetProperty("reversalPreview").Text("actualMonth").ShouldBe("2026-12");
        await client.ReverseOkAsync(finance, lines[0].Id(), "Aralık tahsilatı yanlış");
        await AssertActualAsync(
            client,
            owner,
            tenant,
            december: (95_000, 1),
            november: (95_000, 1)
        );
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());

        // Kasım tarihli tahsilatın geri alınması Kasım'ı düşürür, Aralık'ı değiştirmez.
        var november = await client.LineOkAsync(owner, lines[1].Id());
        november.GetProperty("reversalPreview").Text("actualMonth").ShouldBe("2026-11");
        november
            .GetProperty("reversalPreview")
            .GetProperty("pastMonth")
            .GetBoolean()
            .ShouldBeTrue();
        await client.ReverseOkAsync(owner, lines[1].Id(), "Kasım tahsilatı yanlış");
        await AssertActualAsync(client, owner, tenant, december: (95_000, 1), november: (0, 0));
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
    }

    [Fact]
    public async Task ReverseCollection_SummaryRefreshes()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Özet Yenilenir"
        );
        var (_, job) = await client.WonJobAsync(owner, customer, "Özet", WonDate, "3.000", 3);
        var lines = job.JobLines();
        var today = factory.Today();
        await client.CollectOkAsync(finance, lines[0].Id(), "1.000,00", today);
        await client.CollectOkAsync(finance, lines[1].Id(), "1.000,00", today);
        AssertSummary(await client.CollectionSummaryOkAsync(owner), (2000, 2), (0, 0), (1000, 1));

        await client.ReverseOkAsync(finance, lines[0].Id(), "GECİKTİ'ye döner");
        AssertSummary(
            await client.CollectionSummaryOkAsync(owner),
            (1000, 1),
            (1000, 1),
            (1000, 1)
        );
        (await client.ListLinesOkAsync(owner, "overdue")).Ids().ShouldBe([lines[0].Id()]);
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());

        await client.ReverseOkAsync(owner, lines[1].Id(), "BEKLİYOR'a döner");
        AssertSummary(await client.CollectionSummaryOkAsync(owner), (0, 0), (1000, 1), (2000, 2));
        (await client.ListLinesOkAsync(owner)).Ids().ShouldBe([.. lines.Select(l => l.Id())]);
        (await client.ListLinesOkAsync(owner, "collected")).Total().ShouldBe(0);
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
    }

    [Fact]
    public async Task ReverseCollection_EventAndReversalRecord()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Geri Alma Olayı"
        );
        var (_, job) = await client.WonJobAsync(owner, customer, "Olay", WonDate, "300", 3);
        var november = job.JobLines()[0];
        var today = factory.Today();
        var collectedDate = new DateOnly(2026, 11, 20);
        await client.CollectOkAsync(finance, november.Id(), "100,00", collectedDate, "Dekont 7");
        var eventsBefore = await factory.LineEventsAsync(tenant, november.Id());
        var countBefore = await factory.EventCountAsync(tenant);
        factory.Clock.Advance(TimeSpan.FromSeconds(7));
        var at = factory.Clock.GetUtcNow();

        await client.ReverseOkAsync(owner, november.Id(), "  Yanlış satıra girildi.  ");

        (await factory.EventCountAsync(tenant)).ShouldBe(countBefore + 1);
        var events = await factory.LineEventsAsync(tenant, november.Id());
        events.Count.ShouldBe(2);
        Snapshot(events[0]).ShouldBe(Snapshot(eventsBefore.Single()));
        var reversal = (await factory.ReversalsAsync(tenant)).Single();
        var entry = events[1];
        entry.Type.ShouldBe(EventLogType.CollectionReversed);
        entry.OrganizationId.ShouldBe(tenant.OrganizationId);
        entry.EntityType.ShouldBe("revenue_line");
        entry.EntityId.ShouldBe(november.Id());
        entry.RelatedEntityId.ShouldBe(reversal.Id);
        entry.JobNumber.ShouldBe(job.Text("number"));
        entry.Period.ShouldBe(new Period(2026, 11));
        entry.Amount.ShouldBe(100m);
        entry.RemainingAmount.ShouldBeNull();
        entry.Date.ShouldBe(collectedDate);
        entry.PastMonthCorrection.ShouldBe(true);
        entry.FromStatus.ShouldBeNull();
        entry.ToStatus.ShouldBeNull();
        entry.UserId.ShouldBe(tenant.UserId);
        entry.OccurredAt.ShouldBe(at);

        reversal.OrganizationId.ShouldBe(tenant.OrganizationId);
        reversal.RevenueLineId.ShouldBe(november.Id());
        reversal.Reason.ShouldBe("Yanlış satıra girildi.");
        reversal.CollectedNote.ShouldBe("Dekont 7");
        reversal.Amount.ShouldBe(100m);
        reversal.CollectedDate.ShouldBe(collectedDate);
        reversal.ReversedBy.ShouldBe(tenant.UserId);
        reversal.ReversedAt.ShouldBe(at);

        // Dönemi geçmiş satırın bu ay tarihli tahsilatı: geri alma geçmiş ay düzeltmesi değildir.
        await client.CollectOkAsync(finance, november.Id(), "100,00", today);
        await client.ReverseOkAsync(finance, november.Id(), "Bu ay da yanlış");
        (await factory.LineEventsAsync(tenant, november.Id()))
            .Select(e => (e.Type, e.PastMonthCorrection))
            .ShouldBe([
                (EventLogType.Collected, true),
                (EventLogType.CollectionReversed, true),
                (EventLogType.Collected, false),
                (EventLogType.CollectionReversed, false),
            ]);

        // Geçmiş: "Tahsil edildi" yerinde, altında geri alma (gerekçe, yapan, zaman).
        var history = (await client.LineOkAsync(finance, november.Id()))
            .GetProperty("events")
            .EnumerateArray()
            .ToArray();
        history
            .Select(e => e.Text("type"))
            .ShouldBe(["collected", "collection_reversed", "collected", "collection_reversed"]);
        history[0].GetProperty("pastMonthCorrection").GetBoolean().ShouldBeTrue();
        history[0].Has("reason").ShouldBeFalse();
        history[1].Text("amount").ShouldBe("100.00");
        history[1].Text("period").ShouldBe("2026-11");
        history[1].Text("date").ShouldBe(collectedDate.Iso());
        history[1].Text("reason").ShouldBe("Yanlış satıra girildi.");
        history[1].Text("userName").ShouldBe(tenant.UserName);
        history[1].GetProperty("occurredAt").GetDateTimeOffset().ShouldBe(at);
        history[1].GetProperty("pastMonthCorrection").GetBoolean().ShouldBeTrue();
        history[1].Has("partial").ShouldBeFalse();
        history[3].Text("reason").ShouldBe("Bu ay da yanlış");
        history[3].GetProperty("pastMonthCorrection").GetBoolean().ShouldBeFalse();
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
    }

    [Fact]
    public async Task ReverseCollection_NoTextInEventLog()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Metin Sızmaz"
        );
        var (_, job) = await client.WonJobAsync(owner, customer, "KVKK", WonDate, "300", 3);
        var lines = job.JobLines();
        var marker = CustomerRequests.NewToken();
        var note = $"Gizli-not-{marker}";
        var reason = $"Gizli-gerekce-{marker}";
        var today = factory.Today();
        await client.CollectOkAsync(finance, lines[0].Id(), "100,00", today, note);

        // Hata yanıtları gerekçeyi yansıtmaz: alan hatası, tahsil edilmemiş satır, eski sürüm.
        var line = await client.LineOkAsync(finance, lines[0].Id());
        var rejected = new[]
        {
            (lines[0].Id(), reason + new string('g', 501), line.Version()),
            (lines[1].Id(), reason, (await client.LineOkAsync(finance, lines[1].Id())).Version()),
            (lines[0].Id(), reason, line.Version() + 1),
        };
        foreach (var (id, text, version) in rejected)
        {
            using var response = await client.ReverseAsync(
                finance,
                id,
                CollectionRequests.ReverseBody(text, version)
            );
            ((int)response.StatusCode).ShouldBeOneOf(400, 409);
            (await response.Content.ReadAsStringAsync()).ShouldNotContain(marker);
        }

        await client.ReverseOkAsync(finance, lines[0].Id(), reason);

        // Olay kaydının hiçbir sütunu metni taşımaz; metin yalnız geri alma kaydındadır.
        List<string> rows = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            rows = await db
                .Database.SqlQuery<string>(
                    $"SELECT to_jsonb(e)::text AS \"Value\" FROM event_log e WHERE e.organization_id = {tenant.OrganizationId}"
                )
                .ToListAsync()
        );
        rows.ShouldContain(r => r.Contains("\"CollectionReversed\""));
        rows.ShouldAllBe(r => !r.Contains(marker));
        var stored = (await factory.ReversalsAsync(tenant)).Single();
        (stored.Reason, stored.CollectedNote).ShouldBe((reason, note));

        // Uygulama logları gerekçeyi ve notu içermez.
        factory.CapturedLogs.ShouldAllBe(m => !m.Contains(marker));
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
    }

    [Theory]
    [InlineData("", ReasonRequired)]
    [InlineData("   ", ReasonRequired)]
    [InlineData("\t\n ", ReasonRequired)]
    [InlineData("501", ReasonTooLong)]
    [InlineData("501-padded", ReasonTooLong)]
    public async Task ReverseCollection_InvalidReason_NothingWritten(string reason, string message)
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Geçersiz Gerekçe"
        );
        var (_, job) = await client.WonJobAsync(owner, customer, "Gerekçe", WonDate, "300", 3);
        var collected = await client.CollectOkAsync(
            finance,
            job.JobLines()[0].Id(),
            "100,00",
            factory.Today()
        );
        var before = await factory.CollectionStateAsync(tenant);
        var text = reason switch
        {
            "501" => new string('g', 501),
            "501-padded" => " " + new string('g', 501) + " ",
            _ => reason,
        };

        using var response = await client.ReverseAsync(
            finance,
            collected.Id(),
            CollectionRequests.ReverseBody(text, collected.Version())
        );

        (
            await response.ShouldBeProblemAsync(
                HttpStatusCode.BadRequest,
                "request.validation_failed"
            )
        )
            .FieldErrors()
            .ShouldBe([("reason", message)]);
        (await factory.CollectionStateAsync(tenant)).ShouldBe(before);
        (await factory.ReversalsAsync(tenant)).ShouldBeEmpty();
        (await client.LineOkAsync(finance, collected.Id()))
            .GetRawText()
            .ShouldBe(collected.GetRawText());
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());

        // Sınır kabul: 500 karakter (kırpılmış).
        var limit = new string('g', 500);
        (await client.ReverseOkAsync(finance, collected.Id(), " " + limit + " "))
            .Text("status")
            .ShouldBe("overdue");
        (await factory.ReversalsAsync(tenant)).Single().Reason.ShouldBe(limit);
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
    }

    [Theory]
    [InlineData("append-throws")]
    [InlineData("insert-rejected")]
    [InlineData("reversal-rejected")]
    public async Task ReverseCollection_EventAppendFails_NothingWritten(string failure)
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            $"Geri Alma Atomik {failure}"
        );
        var (_, job) = await client.WonJobAsync(owner, customer, "Atomik", WonDate, "300", 3);
        var line = await client.CollectOkAsync(
            finance,
            job.JobLines()[0].Id(),
            "100,00",
            factory.Today(),
            "Atomik not"
        );
        var before = await factory.CollectionStateAsync(tenant);

        await using var failing = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                if (failure == "reversal-rejected")
                {
                    var original = services.Last(d =>
                        d.ServiceType == typeof(IRevenueLineRepository)
                    );
                    services.Remove(original);
                    services.AddScoped<IRevenueLineRepository>(
                        provider => new RejectingReversalRepository(
                            (IRevenueLineRepository)
                                ActivatorUtilities.CreateInstance(
                                    provider,
                                    original.ImplementationType!
                                )
                        )
                    );
                }
                else
                {
                    var original = services.Last(d => d.ServiceType == typeof(IEventLog));
                    services.Remove(original);
                    services.AddScoped<IEventLog>(provider => new FailingEventLog(
                        (IEventLog)
                            ActivatorUtilities.CreateInstance(
                                provider,
                                original.ImplementationType!
                            ),
                        failure
                    ));
                }
            })
        );
        using var failingClient = failing.CreateClient();
        using var response = await failingClient.ReverseAsync(
            finance,
            line.Id(),
            CollectionRequests.ReverseBody("Atomik gerekçe", line.Version())
        );

        await response.ShouldBeProblemAsync(HttpStatusCode.InternalServerError, "server.error");
        (await factory.CollectionStateAsync(tenant)).ShouldBe(before);
        (await factory.ReversalsAsync(tenant)).ShouldBeEmpty();
        (await client.LineOkAsync(finance, line.Id())).GetRawText().ShouldBe(line.GetRawText());
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());

        // Yazılabildiğinde aynı geri alma (aynı sürümle) uygulanır.
        using var ok = await client.ReverseAsync(
            finance,
            line.Id(),
            CollectionRequests.ReverseBody("Atomik gerekçe", line.Version())
        );
        ok.StatusCode.ShouldBe(HttpStatusCode.OK, await ok.Content.ReadAsStringAsync());
        (await factory.LineEventsAsync(tenant, line.Id()))
            .Select(e => e.Type)
            .ShouldBe([EventLogType.Collected, EventLogType.CollectionReversed]);
        (await factory.ReversalsAsync(tenant)).Single().CollectedNote.ShouldBe("Atomik not");
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
    }

    [Fact]
    public async Task ReverseCollection_NotCollected_Conflict()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Tahsil Edilmemiş"
        );
        var (_, job) = await client.WonJobAsync(owner, customer, "Açık", WonDate, "300", 3);
        var lines = job.JobLines();
        var today = factory.Today();
        var collected = await client.CollectOkAsync(finance, lines[2].Id(), "100,00", today);
        var before = await factory.CollectionStateAsync(tenant);

        // GECİKTİ ve BEKLİYOR satır: güncel ya da eski sürümle 409 not_collected (sürümden önce denetlenir).
        foreach (var open in new[] { lines[0], lines[1] })
        {
            var current = await client.LineOkAsync(finance, open.Id());
            foreach (var version in new[] { current.Version(), current.Version() + 1 })
            {
                foreach (var session in new[] { owner, finance })
                {
                    using var response = await client.ReverseAsync(
                        session,
                        open.Id(),
                        CollectionRequests.ReverseBody("Geri al", version)
                    );
                    await response.ShouldBeProblemAsync(
                        HttpStatusCode.Conflict,
                        "revenue_line.not_collected"
                    );
                }
            }
        }

        // Tahsil edilmiş satırda eski sürüm: çakışma.
        using var stale = await client.ReverseAsync(
            finance,
            collected.Id(),
            CollectionRequests.ReverseBody("Geri al", collected.Version() + 1)
        );
        var problem = await stale.ShouldBeProblemAsync(
            HttpStatusCode.Conflict,
            "revenue_line.concurrency_conflict"
        );
        problem.GetProperty("title").GetString().ShouldBe("Bu satır siz işlem yaparken değişti.");
        (await factory.CollectionStateAsync(tenant)).ShouldBe(before);
        (await factory.ReversalsAsync(tenant)).ShouldBeEmpty();
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());

        // Geri alındıktan sonra ikinci geri alma (yeni sürümle de) reddedilir.
        var reversed = await client.ReverseOkAsync(finance, collected.Id(), "Bir kez");
        var afterFirst = await factory.CollectionStateAsync(tenant);
        using var again = await client.ReverseAsync(
            owner,
            collected.Id(),
            CollectionRequests.ReverseBody("İki kez", reversed.Version())
        );
        await again.ShouldBeProblemAsync(HttpStatusCode.Conflict, "revenue_line.not_collected");
        (await factory.CollectionStateAsync(tenant)).ShouldBe(afterFirst);
        (await factory.ReversalsAsync(tenant)).Count.ShouldBe(1);
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
    }

    [Fact]
    public async Task ReverseCollection_Concurrent_OneWins()
    {
        using var setup = factory.CreateClient();
        var (tenant, owner, finance, customer) = await setup.CollectionTenantAsync(
            factory,
            "Eşzamanlı Geri Alma"
        );
        var (_, job) = await setup.WonJobAsync(owner, customer, "Yarış", WonDate, "1.200", 3);
        var today = factory.Today();

        foreach (var line in job.JobLines())
        {
            var current = await setup.CollectOkAsync(finance, line.Id(), "400,00", today);
            var eventsBefore = await factory.EventCountAsync(tenant);
            var reversalsBefore = (await factory.ReversalsAsync(tenant)).Count;
            var clients = Enumerable.Range(0, 4).Select(_ => factory.CreateClient()).ToList();
            var responses = await Task.WhenAll(
                clients.Select(
                    (c, i) =>
                        c.ReverseAsync(
                            i % 2 == 0 ? owner : finance,
                            current.Id(),
                            CollectionRequests.ReverseBody($"Yarış {i}", current.Version())
                        )
                )
            );

            responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
            foreach (var loser in responses.Where(r => r.StatusCode != HttpStatusCode.OK))
            {
                loser.StatusCode.ShouldBe(HttpStatusCode.Conflict);
                (await loser.ReadElementAsync())
                    .Text("code")
                    .ShouldBeOneOf(
                        "revenue_line.concurrency_conflict",
                        "revenue_line.not_collected"
                    );
            }

            (await factory.EventCountAsync(tenant)).ShouldBe(eventsBefore + 1);
            (await factory.LineEventsAsync(tenant, current.Id()))
                .Count(e => e.Type == EventLogType.CollectionReversed)
                .ShouldBe(1);
            (await factory.ReversalsAsync(tenant)).Count.ShouldBe(reversalsBefore + 1);
            (await factory.LinesOfJobAsync(tenant, job.JobId()))
                .Single(l => l.Id == current.Id())
                .Status.ShouldBe(RevenueLineStatus.Pending);
            await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
            foreach (var response in responses)
            {
                response.Dispose();
            }

            foreach (var c in clients)
            {
                c.Dispose();
            }
        }
    }

    /// <summary>Aralık (bu ay) özeti ve Kasım'a ayarlı uygulamadaki Kasım özeti: gerçekleşme ve sayısı.</summary>
    private async Task AssertActualAsync(
        HttpClient client,
        string owner,
        TestTenant tenant,
        (int Whole, int Count) december,
        (int Whole, int Count) november
    )
    {
        var current = await client.CollectionSummaryOkAsync(owner);
        current.Text("month").ShouldBe("2026-12");
        (current.Text("collectedWhole"), current.GetProperty("collectedCount").GetInt32()).ShouldBe(
            (
                december.Whole.ToString(System.Globalization.CultureInfo.InvariantCulture),
                december.Count
            )
        );

        await using var late = factory.AtInstant(
            new DateTimeOffset(2026, 11, 25, 9, 0, 0, TimeSpan.Zero)
        );
        using var lateClient = late.CreateClient();
        var previous = await lateClient.CollectionSummaryOkAsync(
            await lateClient.TokenForAsync(factory, tenant)
        );
        previous.Text("month").ShouldBe("2026-11");
        (
            previous.Text("collectedWhole"),
            previous.GetProperty("collectedCount").GetInt32()
        ).ShouldBe(
            (
                november.Whole.ToString(System.Globalization.CultureInfo.InvariantCulture),
                november.Count
            )
        );
    }

    private static void AssertSummary(
        JsonElement summary,
        (int Whole, int Count) collected,
        (int Whole, int Count) overdue,
        (int Whole, int Count) pending
    )
    {
        static (string, int) Read(JsonElement s, string name) =>
            (s.Text(name + "Whole"), s.GetProperty(name + "Count").GetInt32());
        static (string, int) Expected((int Whole, int Count) v) =>
            (v.Whole.ToString(System.Globalization.CultureInfo.InvariantCulture), v.Count);

        Read(summary, "collected").ShouldBe(Expected(collected));
        Read(summary, "overdue").ShouldBe(Expected(overdue));
        Read(summary, "pending").ShouldBe(Expected(pending));
    }

    private static string Snapshot(EventLogEntry entry) =>
        string.Join(
            '|',
            typeof(EventLogEntry).GetProperties().Select(p => $"{p.Name}={p.GetValue(entry)}")
        );

    /// <summary>
    /// Test-yalnız <see cref="IEventLog"/> dekoratörü: <c>append-throws</c> "Tahsilat geri alındı" eklenirken
    /// düşer; <c>insert-rejected</c> olayı var olmayan bir kullanıcıyla ekler — veritabanı satır güncellemesi ve
    /// geri alma kaydıyla birlikte reddeder.
    /// </summary>
    private sealed class FailingEventLog(IEventLog inner, string failure) : IEventLog
    {
        public void Append(EventLogEntry entry)
        {
            switch (failure)
            {
                case "append-throws":
                    throw new InvalidOperationException("Test: olay kaydı yazılamadı.");
                case "insert-rejected":
                    typeof(EventLogEntry)
                        .GetProperty(
                            nameof(EventLogEntry.UserId),
                            BindingFlags.Public | BindingFlags.Instance
                        )!
                        .SetValue(entry, Guid.CreateVersion7());
                    break;
            }

            inner.Append(entry);
        }

        public Task<IReadOnlyList<EventLogView>> ListForQuoteAsync(
            Guid quoteId,
            CancellationToken cancellationToken
        ) => inner.ListForQuoteAsync(quoteId, cancellationToken);
    }

    /// <summary>
    /// Test-yalnız <see cref="IRevenueLineRepository"/> dekoratörü: geri alma kaydını var olmayan bir
    /// kullanıcıyla ekler — veritabanı (yabancı anahtar) satır güncellemesi ve olayla birlikte reddeder.
    /// </summary>
    private sealed class RejectingReversalRepository(IRevenueLineRepository inner)
        : IRevenueLineRepository
    {
        public Task<RevenueLinePageResult> ListAsync(
            RevenueLineFilter filter,
            string? foldedSearch,
            int page,
            Period currentMonth,
            CancellationToken cancellationToken
        ) => inner.ListAsync(filter, foldedSearch, page, currentMonth, cancellationToken);

        public Task<CollectionSummaryView> GetSummaryAsync(
            Period currentMonth,
            CancellationToken cancellationToken
        ) => inner.GetSummaryAsync(currentMonth, cancellationToken);

        public Task<RevenueLineDetailView?> GetDetailAsync(
            Guid id,
            CancellationToken cancellationToken
        ) => inner.GetDetailAsync(id, cancellationToken);

        public Task<IReadOnlyList<RevenueLineEventView>> ListEventsAsync(
            Guid id,
            CancellationToken cancellationToken
        ) => inner.ListEventsAsync(id, cancellationToken);

        public Task<CollectableLine?> GetForUpdateAsync(
            Guid id,
            CancellationToken cancellationToken
        ) => inner.GetForUpdateAsync(id, cancellationToken);

        public void Add(RevenueLine remainder) => inner.Add(remainder);

        public void AddReversal(CollectionReversal reversal)
        {
            typeof(CollectionReversal)
                .GetProperty(
                    nameof(CollectionReversal.ReversedBy),
                    BindingFlags.Public | BindingFlags.Instance
                )!
                .SetValue(reversal, Guid.CreateVersion7());
            inner.AddReversal(reversal);
        }

        public Task UpdateAsync(
            RevenueLine line,
            uint expectedVersion,
            CancellationToken cancellationToken
        ) => inner.UpdateAsync(line, expectedVersion, cancellationToken);

        public Task SaveAsync(CancellationToken cancellationToken) =>
            inner.SaveAsync(cancellationToken);
    }
}
