using System.Diagnostics;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Jobs;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Collections;

/// <summary>
/// Spec 0012 — AC-5 (GECİKTİ hesaplanır; veritabanındaki süzgeç ve toplamlar domain'le aynı, sınır
/// günlerinde, kurumun saat dilimine göre; plan R3), AC-6 (gerçekleşme tahsilat tarihinin ayına), AC-7
/// (özet kartlar süzgeçten bağımsız, tahsilattan sonra yenilenir), AC-8 (süzgeç, sıra, Türkçe karaktere
/// duyarsız arama, sayfalama, sayılar; 5.000 satırda &lt; 2 sn; plan R8). Bugün 2026-12-06 (İstanbul).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class RevenueLineListTests(ApiFactory factory)
{
    private static readonly DateOnly WonDate = new(2026, 11, 5);

    /// <summary>
    /// Aynı satırlar farklı anlarda: satır başına durum (domain, <c>RevenueLineState</c>) ile veritabanı
    /// süzgeci (<c>overdue</c>, <c>open</c>) ve özet toplamları her anda aynı satırları sayar.
    /// </summary>
    [Fact]
    public async Task Overdue_SqlMatchesDomain_BoundaryDays()
    {
        using var setup = factory.CreateClient();
        var (tenant, owner, _, customer) = await setup.CollectionTenantAsync(
            factory,
            "Gecikme Sınırı"
        );
        var (_, job) = await setup.WonJobAsync(owner, customer, "Sınır", WonDate, "1.000,50", 3);
        var ids = job.JobLines().Select(l => l.Id()).ToArray();

        var instants = new (DateTimeOffset Instant, (string Status, int? Days)[] Expected)[]
        {
            // 30 Kasım 23:59 İstanbul: Kasım hâlâ bu ay.
            (
                new DateTimeOffset(2026, 11, 30, 20, 59, 0, TimeSpan.Zero),
                [("pending", null), ("pending", null), ("pending", null)]
            ),
            // 1 Aralık 00:30 İstanbul (UTC'de hâlâ 30 Kasım): Kasım satırı GECİKTİ · 1 g.
            (
                new DateTimeOffset(2026, 11, 30, 21, 30, 0, TimeSpan.Zero),
                [("overdue", 1), ("pending", null), ("pending", null)]
            ),
            (
                new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.Zero),
                [("overdue", 9), ("pending", null), ("pending", null)]
            ),
            // 1 Ocak 00:30 İstanbul: Kasım 32 g, Aralık 1 g.
            (
                new DateTimeOffset(2026, 12, 31, 21, 30, 0, TimeSpan.Zero),
                [("overdue", 32), ("overdue", 1), ("pending", null)]
            ),
        };

        foreach (var (instant, expected) in instants)
        {
            await using var app = factory.AtInstant(instant);
            using var client = app.CreateClient();
            var session = await client.TokenForAsync(factory, tenant);
            var where = instant.ToString("O");

            var all = await client.ListLinesOkAsync(session, "all");
            all.Ids().ShouldBe(ids, where);
            all.Items()
                .Select(i => (i.Text("status"), i.OptionalInt("overdueDays")))
                .ShouldBe(expected, where);
            foreach (var id in ids)
            {
                var line = await client.LineOkAsync(session, id);
                var item = all.Items().Single(i => i.Id() == id);
                (line.Text("status"), line.OptionalInt("overdueDays")).ShouldBe(
                    (item.Text("status"), item.OptionalInt("overdueDays")),
                    where
                );
            }

            var overdueIds = all.Items()
                .Where(i => i.Text("status") == "overdue")
                .Select(i => i.Id())
                .ToArray();
            var pendingIds = all.Items()
                .Where(i => i.Text("status") == "pending")
                .Select(i => i.Id())
                .ToArray();
            (await client.ListLinesOkAsync(session, "overdue")).Ids().ShouldBe(overdueIds, where);
            (await client.ListLinesOkAsync(session)).Ids().ShouldBe(ids, where);

            var summary = await client.CollectionSummaryOkAsync(session);
            summary
                .Text("month")
                .ShouldBe(Period.FromDate(OrganizationClock.Today(instant)).ToString(), where);
            summary.GetProperty("overdueCount").GetInt32().ShouldBe(overdueIds.Length, where);
            summary.GetProperty("pendingCount").GetInt32().ShouldBe(pendingIds.Length, where);
            summary.Text("overdueWhole").ShouldBe(Whole(333.50m * overdueIds.Length), where);
            summary.Text("pendingWhole").ShouldBe(Whole(333.50m * pendingIds.Length), where);
        }
    }

    [Fact]
    public async Task RevenueLines_NoStoredOverdue()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Saklanmayan Gecikme"
        );
        var (_, job) = await client.WonJobAsync(owner, customer, "Saklanmaz", WonDate, "300", 3);
        var november = job.JobLines()[0];
        november.Text("status").ShouldBe("overdue");
        await client.CollectOkAsync(finance, job.JobLines()[1].Id(), "40,00", factory.Today());

        // Veritabanında yalnız BEKLİYOR ve TAHSİL EDİLDİ saklanır; GECİKTİ sütunu yok.
        List<string> stored = [];
        await factory.WithTenantDbAsync(tenant, async db =>
        {
            stored = await db
                .Database.SqlQuery<string>(
                    $"SELECT DISTINCT status AS \"Value\" FROM revenue_lines WHERE organization_id = {tenant.OrganizationId}"
                )
                .ToListAsync();
            db.Model.FindEntityType(typeof(RevenueLine))!
                .GetProperties()
                .Select(p => p.GetColumnName())
                .ShouldNotContain(c => c.Contains("overdue", StringComparison.Ordinal));
        });
        stored.Order(StringComparer.Ordinal).ShouldBe(["Collected", "Pending"]);
        (await factory.LinesOfJobAsync(tenant, job.JobId()))[0]
            .Status.ShouldBe(RevenueLineStatus.Pending);

        // Aynı satır Kasım içinde bakıldığında BEKLİYOR: durum her gösterimde yeniden hesaplanır.
        await using var app = factory.AtInstant(
            new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero)
        );
        using var novemberClient = app.CreateClient();
        var session = await novemberClient.TokenForAsync(factory, tenant);
        var line = await novemberClient.LineOkAsync(session, november.Id());
        line.Text("status").ShouldBe("pending");
        line.Has("overdueDays").ShouldBeFalse();
        (await novemberClient.ListLinesOkAsync(session, "overdue")).Total().ShouldBe(0);

        // Kısmi tahsilattan kalan geçmiş dönem satırı hemen GECİKTİ.
        var collected = await client.CollectOkAsync(
            finance,
            november.Id(),
            "10,00",
            factory.Today()
        );
        collected.Text("status").ShouldBe("collected");
        var remainder = (await factory.LinesOfJobAsync(tenant, job.JobId())).Single(l =>
            l.Period == new Period(2026, 11) && l.Status == RevenueLineStatus.Pending
        );
        var remainderView = await client.LineOkAsync(owner, remainder.Id);
        remainderView.Text("status").ShouldBe("overdue");
        remainderView.GetProperty("overdueDays").GetInt32().ShouldBe(6);
    }

    [Fact]
    public async Task Summary_ActualByCollectionMonth()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Gerçekleşme Ayı"
        );
        var (_, job) = await client.WonJobAsync(owner, customer, "Ay", WonDate, "3.000", 3);
        var lines = job.JobLines();
        (await client.CollectionSummaryOkAsync(owner)).Text("collectedWhole").ShouldBe("0");

        // Kasım satırı Aralık'ta (geç, kısmi) ve Ocak satırı Aralık'ta (erken): ikisi de Aralık'a.
        await client.CollectOkAsync(finance, lines[0].Id(), "500,50", new DateOnly(2026, 12, 3));
        await client.CollectOkAsync(finance, lines[2].Id(), "1.000,00", new DateOnly(2026, 12, 4));

        // Aralık satırı Kasım tarihli tahsilat: Kasım'a yazılır, Aralık'a değil.
        await client.CollectOkAsync(finance, lines[1].Id(), "1.000,00", new DateOnly(2026, 11, 20));

        var december = await client.CollectionSummaryOkAsync(owner);
        december.Text("month").ShouldBe("2026-12");
        december.Text("collectedWhole").ShouldBe("1501");
        december.GetProperty("collectedCount").GetInt32().ShouldBe(2);
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());

        await using var late = factory.AtInstant(
            new DateTimeOffset(2026, 11, 25, 9, 0, 0, TimeSpan.Zero)
        );
        using var lateClient = late.CreateClient();
        var novemberSummary = await lateClient.CollectionSummaryOkAsync(
            await lateClient.TokenForAsync(factory, tenant)
        );
        novemberSummary.Text("month").ShouldBe("2026-11");
        novemberSummary.Text("collectedWhole").ShouldBe("1000");
        novemberSummary.GetProperty("collectedCount").GetInt32().ShouldBe(1);

        await using var next = factory.AtInstant(
            new DateTimeOffset(2027, 1, 10, 9, 0, 0, TimeSpan.Zero)
        );
        using var nextClient = next.CreateClient();
        var januarySummary = await nextClient.CollectionSummaryOkAsync(
            await nextClient.TokenForAsync(factory, tenant)
        );
        januarySummary.Text("month").ShouldBe("2027-01");
        januarySummary.Text("collectedWhole").ShouldBe("0");
        januarySummary.GetProperty("collectedCount").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Summary_OverdueAndPending_IgnoreFilter()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, _, customer) = await client.CollectionTenantAsync(
            factory,
            "Özet Süzgeç"
        );
        await SummaryJobsAsync(client, owner, customer);
        var summary = await client.CollectionSummaryOkAsync(owner);
        summary.Text("month").ShouldBe("2026-12");
        summary.Text("overdueWhole").ShouldBe("2334");
        summary.GetProperty("overdueCount").GetInt32().ShouldBe(3);
        summary.Text("pendingWhole").ShouldBe("2667");
        summary.GetProperty("pendingCount").GetInt32().ShouldBe(4);
        summary.Text("collectedWhole").ShouldBe("0");
        summary.GetProperty("collectedCount").GetInt32().ShouldBe(0);

        // Süzgeç ve arama listeyi değiştirir, özeti değiştirmez.
        (await client.ListLinesOkAsync(owner, "overdue")).Total().ShouldBe(3);
        (await client.ListLinesOkAsync(owner, "collected")).Total().ShouldBe(0);
        (await client.ListLinesOkAsync(owner, "all", "yok-boyle-bir-sey")).Total().ShouldBe(0);
        using var filtered = await client.SendAsync(
            HttpMethod.Get,
            CollectionRequests.BasePath + "/summary?status=collected&search=yok",
            owner
        );
        (await filtered.ReadElementAsync()).GetRawText().ShouldBe(summary.GetRawText());
        (await client.CollectionSummaryOkAsync(owner)).GetRawText().ShouldBe(summary.GetRawText());
        _ = tenant;
    }

    [Fact]
    public async Task Summary_RefreshesAfterCollect()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Özet Yenileme"
        );
        var (october, _) = await SummaryJobsAsync(client, owner, customer);
        var today = factory.Today();

        await client.CollectOkAsync(finance, october.JobLines()[0].Id(), "500,00", today);
        var afterPartial = await client.CollectionSummaryOkAsync(owner);
        afterPartial.Text("collectedWhole").ShouldBe("500");
        afterPartial.GetProperty("collectedCount").GetInt32().ShouldBe(1);
        afterPartial.Text("overdueWhole").ShouldBe("1834");
        afterPartial.GetProperty("overdueCount").GetInt32().ShouldBe(3);
        afterPartial.Text("pendingWhole").ShouldBe("2667");

        await client.CollectOkAsync(finance, october.JobLines()[2].Id(), "1.000,01", today);
        var afterFull = await client.CollectionSummaryOkAsync(owner);
        afterFull.Text("collectedWhole").ShouldBe("1500");
        afterFull.GetProperty("collectedCount").GetInt32().ShouldBe(2);
        afterFull.Text("overdueWhole").ShouldBe("1834");
        afterFull.Text("pendingWhole").ShouldBe("1667");
        afterFull.GetProperty("pendingCount").GetInt32().ShouldBe(3);
        await factory.ShouldKeepContractSumAsync(tenant, october.JobId());
    }

    [Fact]
    public async Task ListRevenueLines_FiltersOrderSearchPaging()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Liste Sıra {token}", UserRole.Owner);
        await factory.SeedJobsAsync(
            tenant,
            26,
            2,
            new Period(2026, 11),
            i => i % 3 == 0 ? "Çağlayan Ambalaj A.Ş." : "Defne Enerji Ltd.",
            1_200m
        );
        var owner = await client.TokenForAsync(factory, tenant);

        // Varsayılan Açık; sıra dönem → iş no; 51. satır ikinci sayfada.
        var first = await client.ListLinesOkAsync(owner);
        first.Total().ShouldBe(52);
        first.OrganizationTotal().ShouldBe(52);
        first.GetProperty("page").GetInt32().ShouldBe(1);
        first.GetProperty("pageSize").GetInt32().ShouldBe(50);
        var expectedFirst = Enumerable
            .Range(1, 26)
            .Select(i => (Job: $"İŞ-{i:D3}", Period: "2026-11"))
            .Concat(Enumerable.Range(1, 24).Select(i => (Job: $"İŞ-{i:D3}", Period: "2026-12")))
            .ToArray();
        first.Items().Select(i => (i.Text("jobNumber"), i.Text("period"))).ShouldBe(expectedFirst);
        first.Items()[0].Text("amount").ShouldBe("600.00");
        first.Items()[0].Text("amountWhole").ShouldBe("600");
        first.Items()[0].Text("customerTitle").ShouldBe("Defne Enerji Ltd.");
        first.Items()[0].Text("status").ShouldBe("overdue");
        first.Items()[0].GetProperty("overdueDays").GetInt32().ShouldBe(6);
        first.Items()[26].Text("status").ShouldBe("pending");
        first.Items()[26].Has("overdueDays").ShouldBeFalse();
        var second = await client.ListLinesOkAsync(owner, page: 2);
        second
            .Items()
            .Select(i => (i.Text("jobNumber"), i.Text("period")))
            .ShouldBe([("İŞ-025", "2026-12"), ("İŞ-026", "2026-12")]);
        second.Total().ShouldBe(52);

        // Kısmi tahsilat (İŞ-002 Kasım) ve tam tahsilat (İŞ-003 Aralık).
        var job2November = first.Items()[1];
        var job3December = first.Items()[28];
        job3December.Text("jobNumber").ShouldBe("İŞ-003");
        await client.CollectOkAsync(owner, job2November.Id(), "100,00", factory.Today());
        await client.CollectOkAsync(owner, job3December.Id(), "600,00", factory.Today());

        var all = await client.ListLinesOkAsync(owner, "all");
        all.Total().ShouldBe(53);
        all.OrganizationTotal().ShouldBe(53);
        all.Items()
            .Take(4)
            .Select(i => (i.Text("jobNumber"), i.Text("amount"), i.Text("status")))
            .ShouldBe([
                ("İŞ-001", "600.00", "overdue"),
                ("İŞ-002", "100.00", "collected"),
                ("İŞ-002", "500.00", "overdue"),
                ("İŞ-003", "600.00", "overdue"),
            ]);
        all.Items()[1].Text("collectedDate").ShouldBe(factory.Today().Iso());
        all.Items()[2].Has("collectedDate").ShouldBeFalse();

        var collected = await client.ListLinesOkAsync(owner, "collected");
        collected.Ids().ShouldBe([job2November.Id(), job3December.Id()]);
        collected.Total().ShouldBe(2);
        collected.OrganizationTotal().ShouldBe(53);
        var open = await client.ListLinesOkAsync(owner, "open");
        open.Total().ShouldBe(51);
        open.Statuses().ShouldAllBe(s => s == "pending" || s == "overdue");
        (await client.ListLinesOkAsync(owner, "open", page: 2)).Items().Length.ShouldBe(1);
        var overdue = await client.ListLinesOkAsync(owner, "overdue");
        overdue.Total().ShouldBe(26);
        overdue.Statuses().ShouldAllBe(s => s == "overdue");
        overdue.Items().Select(i => i.Text("period")).ShouldAllBe(p => p == "2026-11");

        // Arama iş no ve müşteride, Türkçe karaktere ve büyük/küçük harfe duyarsız.
        foreach (var search in new[] { "iş-001", "IS-001", "İŞ-001", "is-001" })
        {
            var found = await client.ListLinesOkAsync(owner, "all", search);
            found.Items().Select(i => i.Text("jobNumber")).ShouldBe(["İŞ-001", "İŞ-001"], search);
            found.OrganizationTotal().ShouldBe(53);
        }

        foreach (var search in new[] { "caglayan", "ÇAĞLAYAN", "Çağlayan ambalaj" })
        {
            var found = await client.ListLinesOkAsync(owner, "all", search);
            found.Total().ShouldBe(16, search);
            found
                .Items()
                .Select(i => i.Text("customerTitle"))
                .ShouldAllBe(t => t == "Çağlayan Ambalaj A.Ş.");
            found.OrganizationTotal().ShouldBe(53);
        }

        (await client.ListLinesOkAsync(owner, "open", "caglayan")).Total().ShouldBe(15);
        (await client.ListLinesOkAsync(owner, "all", "%")).Total().ShouldBe(0);
        (await client.ListLinesOkAsync(owner, "all", "_")).Total().ShouldBe(0);

        using var invalid = await client.ListLinesAsync(owner, "gecikti");
        await invalid.ShouldBeProblemAsync(
            System.Net.HttpStatusCode.BadRequest,
            "request.validation_failed"
        );
        using var badPage = await client.ListLinesAsync(owner, page: 0);
        await badPage.ShouldBeProblemAsync(
            System.Net.HttpStatusCode.BadRequest,
            "request.validation_failed"
        );
    }

    /// <summary>Plan R8: 5.000 satırlı kurumda (ısınmadan sonra) liste ve özet birlikte 2 sn'nin altında.</summary>
    [Fact]
    public async Task ListRevenueLines_5000Lines_Under2s()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Performans {token}", UserRole.Owner);
        await factory.SeedJobsAsync(
            tenant,
            417,
            12,
            new Period(2026, 6),
            i => $"Performans Müşterisi {i % 40:D2}",
            12_000.12m
        );
        var owner = await client.TokenForAsync(factory, tenant);

        // Isınma.
        (await client.ListLinesOkAsync(owner, "all")).OrganizationTotal().ShouldBe(5004);
        await client.CollectionSummaryOkAsync(owner);

        var stopwatch = Stopwatch.StartNew();
        var open = await client.ListLinesOkAsync(owner);
        var summary = await client.CollectionSummaryOkAsync(owner);
        stopwatch.Stop();

        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(2));
        open.Total().ShouldBe(5004);
        open.Items().Length.ShouldBe(50);
        summary.GetProperty("overdueCount").GetInt32().ShouldBe(417 * 6);
        summary.GetProperty("pendingCount").GetInt32().ShouldBe(417 * 6);

        foreach (
            var (status, search, page) in new[]
            {
                ("overdue", (string?)null, 50),
                ("all", "musterisi 07", 1),
                ("open", null, 101),
            }
        )
        {
            var timer = Stopwatch.StartNew();
            await client.ListLinesOkAsync(owner, status, search, page);
            timer.Stop();
            timer.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(2), $"{status} {search} {page}");
        }
    }

    /// <summary>
    /// Ekim'de 4 taksit (1000.01 × 3 + 999.99; Ekim–Ocak) ve Kasım'da 3 taksit (333.50 × 3; Kasım–Ocak):
    /// 6 Aralık'ta GECİKTİ Ekim, Kasım, Kasım = 2333.52 (3); bekleyen 2667.00 (4).
    /// </summary>
    private static async Task<(
        System.Text.Json.JsonElement October,
        System.Text.Json.JsonElement November
    )> SummaryJobsAsync(HttpClient client, string owner, Guid customer)
    {
        var (_, october) = await client.WonJobAsync(
            owner,
            customer,
            "Ekim",
            new DateOnly(2026, 10, 10),
            "4.000,02",
            4
        );
        october
            .JobLines()
            .Select(l => l.Text("amount"))
            .ShouldBe(["1000.01", "1000.01", "1000.01", "999.99"]);
        var (_, november) = await client.WonJobAsync(
            owner,
            customer,
            "Kasım",
            WonDate,
            "1.000,50",
            3
        );
        return (october, november);
    }

    /// <summary>
    /// Spec 0031 — AC-4 (Req 7, 8; plan R5): iptal edilmiş işin tahsil edilmemiş satırları "Açık" ve "GECİKTİ"
    /// süzgeçlerinde görünmez, "Tümü"nde İPTAL görünür; tahsil edilmiş satırları "TAHSİL EDİLDİ" ve "Tümü"nde kalır.
    /// Özetin geciken ve bekleyen kartları iptal işin açık satırlarını (gecikmiş dahil) saymaz; gerçekleşme değişmez.
    /// </summary>
    [Fact]
    public async Task RevenueLineList_CancelledJob_FiltersAndSummary()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "İptal Süzgeç"
        );

        // İki eş iş (3 × 1000): Kasım GECİKTİ, Aralık ve Ocak BEKLİYOR; ikisinde de Aralık tahsil edilir.
        var (_, kept) = await client.WonJobAsync(owner, customer, "Kalan", WonDate, "3.000", 3);
        var (cancelQuote, toCancel) = await client.WonJobAsync(
            owner,
            customer,
            "İptal",
            WonDate,
            "3.000",
            3
        );
        await client.CollectOkAsync(finance, kept.JobLines()[1].Id(), "1000,00", factory.Today());
        await client.CollectOkAsync(
            finance,
            toCancel.JobLines()[1].Id(),
            "1000,00",
            factory.Today()
        );
        var before = await client.CollectionSummaryOkAsync(owner);
        Card(before, "overdue").ShouldBe(("2000", 2));
        Card(before, "pending").ShouldBe(("2000", 2));
        Card(before, "collected").ShouldBe(("2000", 2));

        await client.CancelJobOkAsync(
            owner,
            await client.JobOkAsync(owner, cancelQuote.Id()),
            "Fesih"
        );

        var after = await client.CollectionSummaryOkAsync(owner);
        Card(after, "overdue").ShouldBe(("1000", 1));
        Card(after, "pending").ShouldBe(("1000", 1));
        Card(after, "collected").ShouldBe(("2000", 2));

        var keptIds = kept.JobLines().Select(l => l.Id()).ToArray();
        var cancelIds = toCancel.JobLines().Select(l => l.Id()).ToArray();
        (await client.ListLinesOkAsync(owner)).Ids().ShouldBe([keptIds[0], keptIds[2]]);
        (await client.ListLinesOkAsync(owner, "overdue")).Ids().ShouldBe([keptIds[0]]);
        (await client.ListLinesOkAsync(owner, "collected"))
            .Ids()
            .ShouldBe([keptIds[1], cancelIds[1]], ignoreOrder: true);
        var all = await client.ListLinesOkAsync(owner, "all");
        all.Total().ShouldBe(6);
        all.Items()
            .Where(i => cancelIds.Contains(i.Id()))
            .Select(i => (i.Id(), i.Text("status"), i.Has("overdueDays")))
            .ShouldBe(
                [
                    (cancelIds[0], "cancelled", false),
                    (cancelIds[1], "collected", false),
                    (cancelIds[2], "cancelled", false),
                ],
                ignoreOrder: true
            );
        all.Items().Single(i => i.Id() == keptIds[0]).Text("status").ShouldBe("overdue");
        await factory.ShouldKeepContractSumAsync(tenant, toCancel.JobId());
    }

    private static (string Whole, int Count) Card(
        System.Text.Json.JsonElement summary,
        string name
    ) => (summary.Text(name + "Whole"), summary.GetProperty(name + "Count").GetInt32());

    private static string Whole(decimal value) =>
        Math.Round(value, 0, MidpointRounding.AwayFromZero)
            .ToString("0", System.Globalization.CultureInfo.InvariantCulture);
}
