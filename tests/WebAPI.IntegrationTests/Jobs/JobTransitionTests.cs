using System.Net;
using System.Text.Json;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Jobs;

/// <summary>
/// Spec 0031 — AC-1 (tamamlama, kapanış bilgisi, olay; satırlar değişmez), AC-2 (tahsil bekleyen satırla 409, hiçbir
/// şey yazılmaz), AC-3 (iptal: gerekçe, kapanış, İPTAL satırlar; satırlar ve Σ değişmez; olay gerekçesiz), AC-5
/// (gerekçe sınırları), AC-6 (kapalı işte ikinci geçiş yok). Bugün 2026-12-06 (İstanbul); işler 2026-11-05'te
/// kazanılır, satırlar Kasım'dan başlar.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class JobTransitionTests(ApiFactory factory)
{
    private const string ReasonRequired = "İptal gerekçesini yazın.";
    private const string ReasonTooLong = "Gerekçe en fazla 500 karakter olabilir.";

    [Fact]
    public async Task CompleteJob_AllCollected_CompletedWithEventAndClosure()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Tamamlama"
        );
        var financeUser = (await factory.UsersAsync(tenant)).Single(u => u.Role == "finance");

        foreach (
            var (session, userName) in new[]
            {
                (owner, tenant.UserName),
                (finance, financeUser.UserName),
            }
        )
        {
            var (quote, opened) = await client.NewJobAsync(owner, customer, $"Tamamla {userName}");
            opened.Text("status").ShouldBe("active");
            opened.Has("closedOn").ShouldBeFalse();
            var job = await client.CollectAllAsync(factory, finance, quote, opened);
            job.LineSummary().ShouldBe((3, "3000.00", 0, "0.00"));
            var linesBefore = await factory.CollectionStateAsync(tenant);
            var eventsBefore = await factory.EventCountAsync(tenant);
            factory.Clock.Advance(TimeSpan.FromSeconds(3));
            var at = factory.Clock.GetUtcNow();

            var completed = await client.CompleteJobOkAsync(session, job);

            completed.Text("status").ShouldBe("completed");
            completed.Text("closedOn").ShouldBe(factory.Today().Iso());
            completed.Text("closedBy").ShouldBe(userName);
            completed.Has("cancelReason").ShouldBeFalse();
            completed.Version().ShouldNotBe(job.Version());
            completed.LineSummary().ShouldBe((3, "3000.00", 0, "0.00"));
            completed.JobLines().Select(l => l.Text("status")).ShouldAllBe(s => s == "collected");
            (await client.JobOkAsync(owner, quote.Id()))
                .GetRawText()
                .ShouldBe(completed.GetRawText());

            // Satırlar yazılmadı; tek olay eklendi.
            var linesAfter = await factory.CollectionStateAsync(tenant);
            StripEventCount(linesAfter).ShouldBe(StripEventCount(linesBefore));
            (await factory.EventCountAsync(tenant)).ShouldBe(eventsBefore + 1);
            var entry = (await factory.JobEventsAsync(tenant, job.JobId())).Single();
            entry.Type.ShouldBe(EventLogType.JobCompleted);
            entry.OrganizationId.ShouldBe(tenant.OrganizationId);
            entry.RelatedEntityId.ShouldBe(quote.Id());
            entry.JobNumber.ShouldBe(job.Text("number"));
            entry.FromJobStatus.ShouldBe(JobStatus.Active);
            entry.ToJobStatus.ShouldBe(JobStatus.Completed);
            entry.ItemCount.ShouldBeNull();
            entry.Amount.ShouldBeNull();
            entry.UserId.ShouldBe(session == owner ? tenant.UserId : financeUser.UserId);
            entry.OccurredAt.ShouldBe(at);

            var stored = await factory.StoredJobAsync(tenant, job.JobId());
            (stored.Status, stored.ClosedOn, stored.ClosedAt, stored.CancelReason).ShouldBe(
                (JobStatus.Completed, factory.Today(), at, (string?)null)
            );

            // Teklif KAZANILDI kalır; teklif ve satır Geçmiş'inde "İş tamamlandı · İŞ-NNN".
            (await client.GetQuoteOkAsync(owner, quote.Id())).Text("status").ShouldBe("won");
            var history = await client.HistoryOkAsync(owner, quote.Id());
            var last = history[^1];
            last.Text("type").ShouldBe("job_completed");
            last.Text("jobNumber").ShouldBe(job.Text("number"));
            last.Text("userName").ShouldBe(userName);
            last.Text("toStatus").ShouldBe("won");
            var lineEvents = (await client.LineOkAsync(owner, job.JobLines()[0].Id()))
                .GetProperty("events")
                .EnumerateArray()
                .ToArray();
            lineEvents[^1].Text("type").ShouldBe("job_completed");
            lineEvents[^1].Text("jobNumber").ShouldBe(job.Text("number"));
            lineEvents[^1].Text("userName").ShouldBe(userName);
            await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
        }
    }

    [Fact]
    public async Task CompleteJob_OpenLines_ConflictNothingWritten()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Tamamlama Engeli"
        );
        var (quote, job) = await client.NewJobAsync(owner, customer, "Açık satırlı");
        var lines = job.JobLines();

        // Kasım satırı GECİKTİ, Aralık BEKLİYOR; biri tahsil edildikten sonra da diğerleri açık.
        lines[0].Text("status").ShouldBe("overdue");
        foreach (var collect in new[] { false, true })
        {
            if (collect)
            {
                await client.CollectOkAsync(finance, lines[1].Id(), "1000,00", factory.Today());
            }

            var current = await client.JobOkAsync(owner, quote.Id());
            current
                .LineSummary()
                .ShouldBe(collect ? (1, "1000.00", 2, "2000.00") : (0, "0.00", 3, "3000.00"));
            var before = await factory.JobStateAsync(tenant);
            foreach (var session in new[] { owner, finance })
            {
                using var response = await client.CompleteJobAsync(
                    session,
                    current.JobId(),
                    JobRequests.CompleteBody(current.Version())
                );
                var problem = await response.ShouldBeProblemAsync(
                    HttpStatusCode.Conflict,
                    "job.has_open_lines"
                );
                problem.Text("title").ShouldBe("Tahsil bekleyen satır varken iş tamamlanamaz.");
            }

            (await factory.JobStateAsync(tenant)).ShouldBe(before);
            (await factory.JobEventsAsync(tenant, job.JobId())).ShouldBeEmpty();
            (await client.JobOkAsync(owner, quote.Id()))
                .GetRawText()
                .ShouldBe(current.GetRawText());
        }

        // İş tüm satırları tahsil edilince kendiliğinden tamamlanmaz.
        var all = await client.CollectAllAsync(
            factory,
            finance,
            quote,
            await client.JobOkAsync(owner, quote.Id())
        );
        all.Text("status").ShouldBe("active");
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
    }

    [Fact]
    public async Task CancelJob_LinesUnchangedSumEqualsContract()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "İptal Satırları"
        );
        var (quote, job) = await client.NewJobAsync(owner, customer, "İptal", "1.250.000,50");
        var lines = job.JobLines();

        // Kasım satırı kısmi tahsil edilir (bölünür); Aralık tam tahsil; kalan ve Ocak açık.
        await client.CollectOkAsync(finance, lines[0].Id(), "250.000,00", factory.Today());
        await client.CollectOkAsync(finance, lines[1].Id(), "416.666,83", factory.Today());
        var current = await client.JobOkAsync(owner, quote.Id());
        current.LineSummary().ShouldBe((2, "666666.83", 2, "583333.67"));
        var linesBefore = StripEventCount(await factory.CollectionStateAsync(tenant));
        var storedBefore = await factory.LinesOfJobAsync(tenant, job.JobId());

        var cancelled = await client.CancelJobOkAsync(finance, current, "  Sözleşme feshedildi.  ");

        cancelled.Text("status").ShouldBe("cancelled");
        cancelled.Text("cancelReason").ShouldBe("Sözleşme feshedildi.");
        cancelled.Text("closedOn").ShouldBe(factory.Today().Iso());
        cancelled.Text("closedBy").ShouldStartWith("Finans");
        cancelled.LineSummary().ShouldBe((2, "666666.83", 2, "583333.67"));
        cancelled
            .JobLines()
            .Select(l => (l.Text("amount"), l.Text("status"), l.Has("overdueDays")))
            .ShouldBe([
                ("250000.00", "collected", false),
                ("166666.83", "cancelled", false),
                ("416666.83", "collected", false),
                ("416666.84", "cancelled", false),
            ]);

        // Satırlar bayt bayt aynı (tutar, dönem, saklanan durum, sürüm); Σ = sözleşme.
        StripEventCount(await factory.CollectionStateAsync(tenant)).ShouldBe(linesBefore);
        (await factory.LinesOfJobAsync(tenant, job.JobId()))
            .Select(l => (l.Id, l.Period, l.Amount, l.Status, l.Version))
            .ShouldBe(storedBefore.Select(l => (l.Id, l.Period, l.Amount, l.Status, l.Version)));
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());

        // Satır paneli: iş durumu; tahsil edilmemiş satır İPTAL (gün yok), tahsil edilmişte geri alma etkisi yok.
        var openLine = await client.LineOkAsync(owner, storedBefore[1].Id);
        (openLine.Text("status"), openLine.Text("jobStatus")).ShouldBe(("cancelled", "cancelled"));
        openLine.Has("overdueDays").ShouldBeFalse();
        var collectedLine = await client.LineOkAsync(owner, lines[1].Id());
        (collectedLine.Text("status"), collectedLine.Text("jobStatus")).ShouldBe(
            ("collected", "cancelled")
        );
        collectedLine.Has("reversalPreview").ShouldBeFalse();
        (await client.GetQuoteOkAsync(owner, quote.Id())).Text("status").ShouldBe("won");
    }

    [Fact]
    public async Task CancelJob_EventWithoutReason()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "İptal Olayı"
        );
        var (quote, job) = await client.NewJobAsync(owner, customer, "İptal olayı");
        await client.CollectOkAsync(finance, job.JobLines()[0].Id(), "400,00", factory.Today());
        var marker = CustomerRequests.NewToken();
        var reason = $"Gizli-iptal-{marker}";
        var current = await client.JobOkAsync(owner, quote.Id());
        var eventsBefore = await factory.EventCountAsync(tenant);
        factory.Clock.Advance(TimeSpan.FromSeconds(5));
        var at = factory.Clock.GetUtcNow();

        await client.CancelJobOkAsync(owner, current, reason);

        (await factory.EventCountAsync(tenant)).ShouldBe(eventsBefore + 1);
        var entry = (await factory.JobEventsAsync(tenant, job.JobId())).Single();
        entry.Type.ShouldBe(EventLogType.JobCancelled);
        entry.EntityType.ShouldBe("job");
        entry.RelatedEntityId.ShouldBe(quote.Id());
        entry.JobNumber.ShouldBe(job.Text("number"));
        entry.FromJobStatus.ShouldBe(JobStatus.Active);
        entry.ToJobStatus.ShouldBe(JobStatus.Cancelled);
        entry.ItemCount.ShouldBe(3);
        entry.Amount.ShouldBe(2_600m);
        entry.UserId.ShouldBe(tenant.UserId);
        entry.OccurredAt.ShouldBe(at);
        (await factory.StoredJobAsync(tenant, job.JobId())).CancelReason.ShouldBe(reason);

        // Olay kaydının hiçbir sütunu gerekçeyi taşımaz.
        List<string> rows = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            rows = await db
                .Database.SqlQuery<string>(
                    $"SELECT to_jsonb(e)::text AS \"Value\" FROM event_log e WHERE e.organization_id = {tenant.OrganizationId}"
                )
                .ToListAsync()
        );
        rows.ShouldContain(r => r.Contains("\"JobCancelled\""));
        rows.ShouldAllBe(r => !r.Contains(marker));

        // Teklif ve satır Geçmiş'i: "İş iptal edildi · İŞ-NNN", gerekçe yok.
        var history = await client.HistoryOkAsync(finance, quote.Id());
        history[^1].Text("type").ShouldBe("job_cancelled");
        history[^1].Text("jobNumber").ShouldBe(job.Text("number"));
        history[^1].GetRawText().ShouldNotContain(marker);
        var lineEvents = (await client.LineOkAsync(finance, job.JobLines()[2].Id()))
            .GetProperty("events")
            .EnumerateArray()
            .ToArray();
        lineEvents.Single().Text("type").ShouldBe("job_cancelled");
        lineEvents.Single().Has("reason").ShouldBeFalse();
        lineEvents.Single().Text("jobNumber").ShouldBe(job.Text("number"));

        // Gerekçe iş bölümünde tüm rollere görünür (Req 10).
        (await client.JobOkAsync(finance, quote.Id())).Text("cancelReason").ShouldBe(reason);
    }

    [Theory]
    [InlineData("", ReasonRequired)]
    [InlineData("   ", ReasonRequired)]
    [InlineData("\t\n ", ReasonRequired)]
    [InlineData("501", ReasonTooLong)]
    [InlineData("501-padded", ReasonTooLong)]
    public async Task CancelJob_InvalidReason_NothingWritten(string reason, string message)
    {
        using var client = factory.CreateClient();
        var (tenant, owner, _, customer) = await client.CollectionTenantAsync(
            factory,
            "Geçersiz İptal Gerekçesi"
        );
        var (quote, job) = await client.NewJobAsync(owner, customer, "Gerekçe");
        var before = await factory.JobStateAsync(tenant);
        var text = reason switch
        {
            "501" => new string('g', 501),
            "501-padded" => " " + new string('g', 501) + " ",
            _ => reason,
        };

        using var response = await client.CancelJobAsync(
            owner,
            job.JobId(),
            JobRequests.CancelBody(text, job.Version())
        );

        (
            await response.ShouldBeProblemAsync(
                HttpStatusCode.BadRequest,
                "request.validation_failed"
            )
        )
            .FieldErrors()
            .ShouldBe([("reason", message)]);
        (await factory.JobStateAsync(tenant)).ShouldBe(before);
        (await client.JobOkAsync(owner, quote.Id())).GetRawText().ShouldBe(job.GetRawText());

        // Sınır kabul: 500 karakter (kırpılmış).
        var limit = new string('g', 500);
        (await client.CancelJobOkAsync(owner, job, " " + limit + " "))
            .Text("cancelReason")
            .ShouldBe(limit);
        (await factory.StoredJobAsync(tenant, job.JobId())).CancelReason.ShouldBe(limit);
    }

    [Fact]
    public async Task JobTransition_SecondTransition_Conflict()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "İkinci Geçiş"
        );
        var (completedQuote, completedJob) = await client.NewJobAsync(owner, customer, "Tamam");
        completedJob = await client.CollectAllAsync(factory, finance, completedQuote, completedJob);
        var completed = await client.CompleteJobOkAsync(owner, completedJob);
        var (_, cancelledJob) = await client.NewJobAsync(owner, customer, "İptal");
        var cancelled = await client.CancelJobOkAsync(owner, cancelledJob, "İlk gerekçe");

        // Eski sürümle AKTİF işte: çakışma iletisi geçişe göre.
        var (activeQuote, active) = await client.NewJobAsync(owner, customer, "Aktif");
        var stale = new[]
        {
            (
                await client.CompleteJobAsync(
                    owner,
                    active.JobId(),
                    JobRequests.CompleteBody(active.Version() + 1)
                ),
                "Bu iş siz işlem yaparken değişti. İş tamamlanmadı."
            ),
            (
                await client.CancelJobAsync(
                    finance,
                    active.JobId(),
                    JobRequests.CancelBody("Eski sürüm", active.Version() + 1)
                ),
                "Bu iş siz işlem yaparken değişti. İş iptal edilmedi."
            ),
        };
        foreach (var (response, title) in stale)
        {
            using (response)
            {
                (
                    await response.ShouldBeProblemAsync(
                        HttpStatusCode.Conflict,
                        "job.concurrency_conflict"
                    )
                )
                    .Text("title")
                    .ShouldBe(title);
            }
        }

        (await client.JobOkAsync(owner, activeQuote.Id())).Text("status").ShouldBe("active");

        // Kapalı işte ikinci geçiş (güncel ya da eski sürümle): 409 job.closed, hiçbir şey yazılmaz.
        var before = await factory.JobStateAsync(tenant);
        foreach (var closed in new[] { completed, cancelled })
        {
            foreach (var version in new[] { closed.Version(), closed.Version() + 1 })
            {
                foreach (var session in new[] { owner, finance })
                {
                    using var complete = await client.CompleteJobAsync(
                        session,
                        closed.JobId(),
                        JobRequests.CompleteBody(version)
                    );
                    await complete.ShouldBeProblemAsync(HttpStatusCode.Conflict, "job.closed");
                    using var cancel = await client.CancelJobAsync(
                        session,
                        closed.JobId(),
                        JobRequests.CancelBody("İkinci gerekçe", version)
                    );
                    await cancel.ShouldBeProblemAsync(HttpStatusCode.Conflict, "job.closed");
                }
            }
        }

        (await factory.JobStateAsync(tenant)).ShouldBe(before);
        (await factory.StoredJobAsync(tenant, cancelled.JobId())).CancelReason.ShouldBe(
            "İlk gerekçe"
        );
        (await factory.JobEventsAsync(tenant, completed.JobId())).Count.ShouldBe(1);
        (await factory.JobEventsAsync(tenant, cancelled.JobId())).Count.ShouldBe(1);
    }

    private static string StripEventCount(string state) =>
        string.Join(
            '\n',
            state.Split('\n').Where(l => !l.StartsWith("olay:", StringComparison.Ordinal))
        );
}

/// <summary>Testin kurumunun kullanıcıları (rol adı ve ad).</summary>
internal static class JobTenantUsers
{
    public static async Task<List<TestTenant>> UsersAsync(
        this ApiFactory factory,
        TestTenant tenant
    )
    {
        List<TestTenant> users = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            users = [
                .. (await db.Users.AsNoTracking().ToListAsync()).Select(u =>
                    tenant with
                    {
                        UserId = u.Id,
                        UserName = u.FullName,
                        Email = u.Email,
                        Role = u.Role.ToName(),
                    }
                ),
            ]
        );
        return users;
    }
}
