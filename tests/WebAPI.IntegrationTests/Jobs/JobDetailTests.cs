using CompanyScorecard.Domain.Common;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;

namespace CompanyScorecard.WebAPI.IntegrationTests.Jobs;

/// <summary>
/// Spec 0037 — iş paneli okuması: AC-1 (teklifli iş: özet, kaynak, satır özeti, satırlar; <c>Job</c> alanları teklifin
/// işiyle aynı — tek kaynak, plan R4), AC-2 (teklifsiz işin kaynağı ve sıfır değerler; süresiz ve sonlandırılmış iş
/// alanları), AC-3 (satır ayrıntısında <c>jobId</c>), AC-10 (Geçmiş: kazanma ya da açılış, ardından sonlandırma,
/// tamamlama, iptal; tahsilat, bölme ve geri alma yok). Paylaşılan saat 2026-12-06 (İstanbul).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class JobDetailTests(ApiFactory factory)
{
    private const string Equal = QuoteWinRequests.Equal;
    private const string OpenEnded = "recurring_open_ended";

    [Fact]
    public async Task GetJob_QuoteJob_SummaryAndLines()
    {
        using var client = factory.CreateClient();
        var (_, owner, finance, customer, title) = await TenantAsync(client, "Teklifli Panel");

        // AC-1 örneği: 6 × ₺105.000,00, Ekim 2026–Mart 2027; Ekim tahsil edildi, Kasım GECİKTİ.
        var (quote, opened) = await client.WonJobAsync(
            owner,
            customer,
            "Pano montajı",
            new DateOnly(2026, 10, 5),
            "630.000,00",
            6,
            "2026-10"
        );
        await client.CollectOkAsync(
            finance,
            opened.JobLines()[0].Id(),
            "105.000,00",
            factory.Today()
        );
        var job = await client.JobOkAsync(owner, quote.Id());

        var detail = await client.JobDetailOkAsync(finance, opened.JobId());

        detail.ShouldMatchJob(job);
        detail.JobId().ShouldBe(opened.JobId());
        detail.Text("number").ShouldBe(opened.Text("number"));
        detail.Text("status").ShouldBe("active");
        detail.Text("customerTitle").ShouldBe(title);
        detail.GetProperty("quoteId").GetGuid().ShouldBe(quote.Id());
        detail.Text("quoteNumber").ShouldBe(quote.Number());
        detail.Has("subject").ShouldBeFalse();
        detail.Text("wonDate").ShouldBe("2026-10-05");
        detail.Text("contractAmount").ShouldBe("630000.00");
        detail.Text("template").ShouldBe(Equal);
        detail.GetProperty("installments").GetInt32().ShouldBe(6);
        detail.LineSummary().ShouldBe((1, "105000.00", 5, "525000.00"));
        var lines = detail.JobLines();
        lines
            .Select(l => (l.Text("period"), l.Text("amount"), l.Text("status")))
            .ShouldBe([
                ("2026-10", "105000.00", "collected"),
                ("2026-11", "105000.00", "overdue"),
                ("2026-12", "105000.00", "pending"),
                ("2027-01", "105000.00", "pending"),
                ("2027-02", "105000.00", "pending"),
                ("2027-03", "105000.00", "pending"),
            ]);
        lines[1].GetProperty("overdueDays").GetInt32().ShouldBeGreaterThan(0);
        lines.Where((_, i) => i != 1).ShouldAllBe(l => !l.Has("overdueDays"));
        lines
            .Sum(l =>
                decimal.Parse(l.Text("amount"), System.Globalization.CultureInfo.InvariantCulture)
            )
            .ShouldBe(630_000m);

        // Kapalı (İPTAL) iş de aynı alanlarla okunur: gerekçe ve kapanış bilgisi.
        var cancelled = await client.CancelJobOkAsync(owner, job, "Sözleşme feshedildi");
        var afterCancel = await client.JobDetailOkAsync(owner, opened.JobId());
        afterCancel.ShouldMatchJob(cancelled);
        afterCancel.Text("cancelReason").ShouldBe("Sözleşme feshedildi");
        afterCancel.LineSummary().ShouldBe((1, "105000.00", 5, "525000.00"));
    }

    [Fact]
    public async Task GetJob_DirectJob_SourceFields()
    {
        using var client = factory.CreateClient();
        var (_, owner, finance, customer, title) = await TenantAsync(client, "Teklifsiz Panel");
        var date = factory.Today();
        var created = await client.CreateDirectJobOkAsync(
            finance,
            JobRequests.DirectJobBody(customer, "Kompresör bakımı", date, "2.000,00", Equal, 2)
        );

        var detail = await client.JobDetailOkAsync(owner, created.JobId());

        detail.Text("number").ShouldBe(created.Text("number"));
        detail.Text("status").ShouldBe("active");
        detail.Text("customerTitle").ShouldBe(title);
        detail.Has("quoteId").ShouldBeFalse();
        detail.Has("quoteNumber").ShouldBeFalse();
        detail.Text("subject").ShouldBe("Kompresör bakımı");
        detail.Text("wonDate").ShouldBe(date.Iso());
        detail.Text("contractAmount").ShouldBe("2000.00");
        detail.Text("template").ShouldBe(Equal);
        detail.Has("closedOn").ShouldBeFalse();
        detail.Has("monthlyAmount").ShouldBeFalse();

        // Öz-eleştiri G5: tahsilatı olmayan işte "Tahsil edilen ₺0,00 · 0 satır" sunucudan gelir.
        detail.LineSummary().ShouldBe((0, "0.00", 2, "2000.00"));
        detail
            .JobLines()
            .Select(l => (l.Text("amount"), l.Text("status")))
            .ShouldBe([("1000.00", "pending"), ("1000.00", "pending")]);
        detail.JobLines()[0].Id().ShouldBe(created.GetProperty("firstLineId").GetGuid());

        // Geçiş yanıtı (Job) ile panel aynı alanları taşır (tek kaynak).
        var cancelled = await client.CancelJobOkAsync(finance, detail, "Vazgeçildi");
        var afterCancel = await client.JobDetailOkAsync(owner, created.JobId());
        afterCancel.ShouldMatchJob(cancelled);
        afterCancel.Text("subject").ShouldBe("Kompresör bakımı");
        afterCancel.JobLines().ShouldAllBe(l => l.Text("status") == "cancelled");
        afterCancel.LineSummary().ShouldBe((0, "0.00", 2, "2000.00"));
    }

    [Fact]
    public async Task GetJob_OpenEnded_Ended_Fields()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer, _) = await TenantAsync(client, "Süresiz Panel");
        var financeUser = (await factory.UsersAsync(tenant)).Single(u => u.Role == "finance");
        var month = Period.FromDate(factory.Today());
        var created = await client.CreateDirectJobOkAsync(
            owner,
            JobRequests.DirectJobBody(
                customer,
                "Süresiz bakım",
                factory.Today(),
                "45.000,00",
                OpenEnded,
                null
            )
        );

        var detail = await client.JobDetailOkAsync(finance, created.JobId());

        detail.Text("template").ShouldBe(OpenEnded);
        detail.Text("monthlyAmount").ShouldBe("45000.00");
        detail.Text("contractAmount").ShouldBe("540000.00");
        detail.JobLines().Length.ShouldBe(12);
        detail.Has("endedPeriod").ShouldBeFalse();
        detail.Has("endedOn").ShouldBeFalse();
        detail.Has("endedBy").ShouldBeFalse();

        var endPeriod = month.AddMonths(2).ToString();
        var ended = await client.EndJobOkAsync(finance, detail, endPeriod);
        var afterEnd = await client.JobDetailOkAsync(owner, created.JobId());

        afterEnd.ShouldMatchJob(ended);
        afterEnd.Text("status").ShouldBe("active");
        afterEnd.Text("endedPeriod").ShouldBe(endPeriod);
        afterEnd.Text("endedOn").ShouldBe(factory.Today().Iso());
        afterEnd.Text("endedBy").ShouldBe(financeUser.UserName);
        afterEnd.Text("contractAmount").ShouldBe("135000.00");
        afterEnd
            .JobLines()
            .Select(l => l.Text("period"))
            .ShouldBe([
                month.ToString(),
                month.AddMonths(1).ToString(),
                month.AddMonths(2).ToString(),
            ]);
        afterEnd.LineSummary().ShouldBe((0, "0.00", 3, "135000.00"));
        await factory.ShouldKeepContractSumAsync(tenant, created.JobId());
    }

    [Fact]
    public async Task RevenueLineDetail_HasJobId()
    {
        using var client = factory.CreateClient();
        var (_, owner, finance, customer, _) = await TenantAsync(client, "Satırın İşi");
        var (_, quoteJob) = await client.NewJobAsync(owner, customer, "Teklifli satırlar");
        var direct = await client.CreateDirectJobOkAsync(
            finance,
            JobRequests.DirectJobBody(customer, "Teklifsiz", factory.Today(), "2.000,00", Equal, 2)
        );

        foreach (var line in quoteJob.JobLines())
        {
            (await client.LineOkAsync(finance, line.Id()))
                .GetProperty("jobId")
                .GetGuid()
                .ShouldBe(quoteJob.JobId());
        }

        // Kısmi tahsilatla bölünerek oluşan satır da işini taşır.
        await client.CollectOkAsync(
            finance,
            quoteJob.JobLines()[1].Id(),
            "400,00",
            factory.Today()
        );
        var split = await client.JobDetailOkAsync(owner, quoteJob.JobId());
        split.JobLines().Length.ShouldBe(4);
        foreach (var line in split.JobLines())
        {
            (await client.LineOkAsync(owner, line.Id()))
                .GetProperty("jobId")
                .GetGuid()
                .ShouldBe(quoteJob.JobId());
        }

        var directLine = await client.LineOkAsync(
            owner,
            direct.GetProperty("firstLineId").GetGuid()
        );
        directLine.GetProperty("jobId").GetGuid().ShouldBe(direct.JobId());
        (await client.JobDetailOkAsync(owner, directLine.GetProperty("jobId").GetGuid()))
            .Text("number")
            .ShouldBe(directLine.Text("jobNumber"));
    }

    [Fact]
    public async Task GetJob_Events_QuoteJob_WonThenClosed()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer, _) = await TenantAsync(client, "Teklifli Geçmiş");
        var financeUser = (await factory.UsersAsync(tenant)).Single(u => u.Role == "finance");

        var wonAt = factory.Clock.GetUtcNow();
        var (completedQuote, completedJob) = await client.NewJobAsync(owner, customer, "Tamam");

        // Tahsilat ve bölme olayları iş Geçmiş'ine girmez.
        await client.CollectOkAsync(
            finance,
            completedJob.JobLines()[0].Id(),
            "400,00",
            factory.Today()
        );
        var all = await client.CollectAllAsync(
            factory,
            finance,
            completedQuote,
            await client.JobOkAsync(owner, completedQuote.Id())
        );
        factory.Clock.Advance(TimeSpan.FromSeconds(7));
        var completedAt = factory.Clock.GetUtcNow();
        await client.CompleteJobOkAsync(finance, all);

        var (cancelledQuote, cancelledJob) = await client.NewJobAsync(owner, customer, "İptal");
        factory.Clock.Advance(TimeSpan.FromSeconds(7));
        var marker = CustomerRequests.NewToken();
        await client.CancelJobOkAsync(owner, cancelledJob, $"Gerekçe {marker}");

        var completed = await client.JobDetailOkAsync(owner, completedJob.JobId());
        completed.EventTypes().ShouldBe(["won", "job_completed"]);
        var events = completed.GetProperty("events").EnumerateArray().ToArray();
        events[0].Text("quoteNumber").ShouldBe(completedQuote.Number());
        events[0].Text("userName").ShouldBe(tenant.UserName);
        events[0].GetProperty("occurredAt").GetDateTimeOffset().ShouldBeGreaterThanOrEqualTo(wonAt);
        events[0].Has("endPeriod").ShouldBeFalse();
        events[1].Text("userName").ShouldBe(financeUser.UserName);
        events[1].GetProperty("occurredAt").GetDateTimeOffset().ShouldBe(completedAt);
        events[1].Has("quoteNumber").ShouldBeFalse();
        events
            .Select(e => e.GetProperty("occurredAt").GetDateTimeOffset())
            .ShouldBeInOrder(SortDirection.Ascending);
        events.ShouldAllBe(e => !e.GetRawText().Contains("@"));

        var cancelled = await client.JobDetailOkAsync(finance, cancelledJob.JobId());
        cancelled.EventTypes().ShouldBe(["won", "job_cancelled"]);
        var cancelledEvents = cancelled.GetProperty("events").EnumerateArray().ToArray();
        cancelledEvents[0].Text("quoteNumber").ShouldBe(cancelledQuote.Number());
        cancelledEvents[1].Text("userName").ShouldBe(tenant.UserName);

        // İptal gerekçesi olayda yok, özetteki gerekçe alanında.
        cancelled.GetProperty("events").GetRawText().ShouldNotContain(marker);
        cancelled.Text("cancelReason").ShouldBe($"Gerekçe {marker}");
    }

    [Fact]
    public async Task GetJob_Events_DirectJob_NoCollectionEvents()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer, _) = await TenantAsync(client, "Teklifsiz Geçmiş");
        var financeUser = (await factory.UsersAsync(tenant)).Single(u => u.Role == "finance");
        var month = Period.FromDate(factory.Today());
        var openedAt = factory.Clock.GetUtcNow();
        var created = await client.CreateDirectJobOkAsync(
            finance,
            JobRequests.DirectJobBody(
                customer,
                "Süresiz geçmiş",
                factory.Today(),
                "45.000,00",
                OpenEnded,
                null
            )
        );
        var firstLine = created.GetProperty("firstLineId").GetGuid();

        // Kısmi tahsilat (bölme) ve geri alma satır Geçmiş'inde kalır.
        factory.Clock.Advance(TimeSpan.FromSeconds(3));
        await client.CollectOkAsync(finance, firstLine, "10.000,00", factory.Today());
        await client.ReverseOkAsync(finance, firstLine, "Yanlış kayıt");
        (await client.LineOkAsync(owner, firstLine))
            .GetProperty("events")
            .EnumerateArray()
            .Select(e => e.Text("type"))
            .ShouldContain("collection_reversed");

        factory.Clock.Advance(TimeSpan.FromSeconds(3));
        var endPeriod = month.AddMonths(2).ToString();
        var ended = await client.EndJobOkAsync(
            owner,
            await client.JobDetailOkAsync(owner, created.JobId()),
            endPeriod
        );
        factory.Clock.Advance(TimeSpan.FromSeconds(3));
        await client.CancelJobOkAsync(finance, ended, "Sözleşme bitti");

        var detail = await client.JobDetailOkAsync(owner, created.JobId());

        detail.EventTypes().ShouldBe(["job_opened", "job_ended", "job_cancelled"]);
        var events = detail.GetProperty("events").EnumerateArray().ToArray();
        events[0].Text("userName").ShouldBe(financeUser.UserName);
        events[0].GetProperty("occurredAt").GetDateTimeOffset().ShouldBe(openedAt);
        events[1].Text("userName").ShouldBe(tenant.UserName);
        events[1].Text("endPeriod").ShouldBe(endPeriod);
        events[2].Text("userName").ShouldBe(financeUser.UserName);
        events.ShouldAllBe(e => !e.Has("quoteNumber"));
        events.Where((_, i) => i != 1).ShouldAllBe(e => !e.Has("endPeriod"));
        events
            .Select(e => e.GetProperty("occurredAt").GetDateTimeOffset())
            .ShouldBeInOrder(SortDirection.Ascending);
    }

    /// <summary>Kendi kurumunda Sahip ve Finans oturumu ile bilinen unvanlı bir müşteri.</summary>
    private async Task<(
        TestTenant Tenant,
        string Owner,
        string Finance,
        Guid Customer,
        string CustomerTitle
    )> TenantAsync(HttpClient client, string name)
    {
        var (tenant, owner, finance, _) = await client.CollectionTenantAsync(factory, name);
        var title = $"Şimşek Elektrik {name} {CustomerRequests.NewToken()}";
        return (tenant, owner, finance, await client.CreateCustomerIdAsync(owner, title), title);
    }
}
