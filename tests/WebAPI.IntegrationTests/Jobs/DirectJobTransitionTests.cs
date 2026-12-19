using System.Globalization;
using System.Net;
using System.Text.Json;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using CompanyScorecard.WebAPI.IntegrationTests.Scorecard;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Jobs;

/// <summary>
/// Spec 0037 (plan R6) — teklifsiz işte geçişler, iş panelinden okunarak: AC-4 (tamamlama, kapanış bilgisi, olay kaydı
/// 0031 Req 11'deki gibi), AC-5 (iptal: tahsil edilmemiş satırlar İPTAL, liste ve özet kartlarda düşer; gerekçe
/// doğrulaması), AC-6 (süresiz işi sonlandırma: satırlar silinir, Σ satır = sözleşme), AC-8 (Satış ve Görüntüleyici:
/// tamamla, iptal, sonlandır 403, hiçbir şey yazılmaz). Davranış değişikliği yoktur; sunucu kuralları 0031/0034'tekidir.
/// Paylaşılan saat 2026-12-06 (İstanbul).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class DirectJobTransitionTests(ApiFactory factory)
{
    private const string Equal = QuoteWinRequests.Equal;
    private const string OpenEnded = "recurring_open_ended";

    [Fact]
    public async Task DirectJob_Complete_Succeeds_EventWritten()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Teklifsiz Tamamlama"
        );
        var financeUser = (await factory.UsersAsync(tenant)).Single(u => u.Role == "finance");
        var created = await client.CreateDirectJobOkAsync(
            owner,
            JobRequests.DirectJobBody(
                customer,
                "Tamamlanacak",
                factory.Today(),
                "2.000,00",
                Equal,
                2
            )
        );
        foreach (var line in (await client.JobDetailOkAsync(owner, created.JobId())).JobLines())
        {
            await client.CollectOkAsync(finance, line.Id(), "1.000,00", factory.Today());
        }

        var detail = await client.JobDetailOkAsync(finance, created.JobId());
        detail.LineSummary().ShouldBe((2, "2000.00", 0, "0.00"));
        var linesBefore = StripEventCount(await factory.CollectionStateAsync(tenant));
        var eventsBefore = await factory.EventCountAsync(tenant);
        factory.Clock.Advance(TimeSpan.FromSeconds(3));
        var at = factory.Clock.GetUtcNow();

        var completed = await client.CompleteJobOkAsync(finance, detail);

        completed.Text("status").ShouldBe("completed");
        completed.Text("closedOn").ShouldBe(factory.Today().Iso());
        completed.Text("closedBy").ShouldBe(financeUser.UserName);
        completed.Has("cancelReason").ShouldBeFalse();
        completed.LineSummary().ShouldBe((2, "2000.00", 0, "0.00"));

        // Panel yeniden okunduğunda aynı iş ve Geçmiş'e "İş tamamlandı" eklenmiş.
        var after = await client.JobDetailOkAsync(owner, created.JobId());
        after.ShouldMatchJob(completed);
        after.EventTypes().ShouldBe(["job_opened", "job_completed"]);
        var last = after.GetProperty("events").EnumerateArray().Last();
        last.Text("userName").ShouldBe(financeUser.UserName);
        last.GetProperty("occurredAt").GetDateTimeOffset().ShouldBe(at);

        // Olay kaydı 0031 Req 11'deki gibi (teklifsiz işte ilgili varlık yok); satırlar yazılmadı.
        (await factory.EventCountAsync(tenant)).ShouldBe(eventsBefore + 1);
        var entry = (await factory.JobEventsAsync(tenant, created.JobId())).Last();
        entry.Type.ShouldBe(EventLogType.JobCompleted);
        entry.EntityType.ShouldBe(EventLogEntry.JobEntityType);
        entry.RelatedEntityId.ShouldBeNull();
        entry.JobNumber.ShouldBe(created.Text("number"));
        entry.FromJobStatus.ShouldBe(JobStatus.Active);
        entry.ToJobStatus.ShouldBe(JobStatus.Completed);
        entry.ItemCount.ShouldBeNull();
        entry.Amount.ShouldBeNull();
        entry.UserId.ShouldBe(financeUser.UserId);
        entry.OccurredAt.ShouldBe(at);
        StripEventCount(await factory.CollectionStateAsync(tenant)).ShouldBe(linesBefore);
        var stored = await factory.StoredJobAsync(tenant, created.JobId());
        (stored.Status, stored.ClosedOn, stored.ClosedAt, stored.ClosedBy).ShouldBe(
            (JobStatus.Completed, factory.Today(), at, financeUser.UserId)
        );
        await factory.ShouldKeepContractSumAsync(tenant, created.JobId());
    }

    [Fact]
    public async Task DirectJob_Cancel_LinesCancelled_SummariesDrop()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Teklifsiz İptal"
        );

        // Ekim 2026'dan üç taksit: Ekim tahsil edilir, Kasım GECİKTİ, Aralık BEKLİYOR.
        var created = await client.CreateDirectJobOkAsync(
            finance,
            JobRequests.DirectJobBody(
                customer,
                "İptal edilecek",
                new DateOnly(2026, 10, 15),
                "3.000,00",
                Equal,
                3,
                "2026-10"
            )
        );
        var lines = (await client.JobDetailOkAsync(owner, created.JobId())).JobLines();
        await client.CollectOkAsync(finance, lines[0].Id(), "1.000,00", factory.Today());
        var detail = await client.JobDetailOkAsync(owner, created.JobId());
        detail
            .JobLines()
            .Select(l => l.Text("status"))
            .ShouldBe(["collected", "overdue", "pending"]);
        var summaryBefore = await client.CollectionSummaryOkAsync(owner);
        (
            summaryBefore.GetProperty("overdueCount").GetInt32(),
            summaryBefore.GetProperty("pendingCount").GetInt32()
        ).ShouldBe((1, 1));
        (await client.ListLinesOkAsync(owner)).Items().Length.ShouldBe(2);
        var storedBefore = await factory.LinesOfJobAsync(tenant, created.JobId());

        var cancelled = await client.CancelJobOkAsync(owner, detail, "  Sözleşme feshedildi.  ");

        cancelled.Text("status").ShouldBe("cancelled");
        cancelled.Text("cancelReason").ShouldBe("Sözleşme feshedildi.");
        cancelled.Text("closedOn").ShouldBe(factory.Today().Iso());
        cancelled.Text("closedBy").ShouldBe(tenant.UserName);
        var after = await client.JobDetailOkAsync(finance, created.JobId());
        after.ShouldMatchJob(cancelled);
        after
            .JobLines()
            .Select(l => (l.Text("status"), l.Has("overdueDays")))
            .ShouldBe([("collected", false), ("cancelled", false), ("cancelled", false)]);
        after.LineSummary().ShouldBe((1, "1000.00", 2, "2000.00"));
        after.EventTypes().ShouldBe(["job_opened", "job_cancelled"]);

        // Liste (Açık, GECİKTİ) ve özet kartlar: iptal işin tahsil edilmemiş satırları düşer; tahsilat kalır.
        var summaryAfter = await client.CollectionSummaryOkAsync(owner);
        (
            summaryAfter.GetProperty("overdueCount").GetInt32(),
            summaryAfter.Text("overdueWhole"),
            summaryAfter.GetProperty("pendingCount").GetInt32(),
            summaryAfter.Text("pendingWhole")
        ).ShouldBe((0, "0", 0, "0"));
        (
            summaryAfter.GetProperty("collectedCount").GetInt32(),
            summaryAfter.Text("collectedWhole")
        ).ShouldBe(
            (
                summaryBefore.GetProperty("collectedCount").GetInt32(),
                summaryBefore.Text("collectedWhole")
            )
        );
        (await client.ListLinesOkAsync(owner)).Items().ShouldBeEmpty();
        (await client.ListLinesOkAsync(owner, "overdue")).Items().ShouldBeEmpty();
        (await client.ListLinesOkAsync(owner, "all")).Items().Length.ShouldBe(3);

        // Satırlar bayt bayt aynı; olay 0031 Req 11'deki gibi (düşen satır sayısı ve tutarı, gerekçesiz).
        (await factory.LinesOfJobAsync(tenant, created.JobId()))
            .Select(l => (l.Id, l.Period, l.Amount, l.Status, l.Version))
            .ShouldBe(storedBefore.Select(l => (l.Id, l.Period, l.Amount, l.Status, l.Version)));
        await factory.ShouldKeepContractSumAsync(tenant, created.JobId());
        var entry = (await factory.JobEventsAsync(tenant, created.JobId())).Last();
        entry.Type.ShouldBe(EventLogType.JobCancelled);
        entry.RelatedEntityId.ShouldBeNull();
        entry.ItemCount.ShouldBe(2);
        entry.Amount.ShouldBe(2_000m);
        entry.UserId.ShouldBe(tenant.UserId);
    }

    /// <summary>
    /// AC-5 (review round 1 F-1): teklifsiz işin iptali karnede de 0031 Req 7'deki gibi yansır — tahsil edilmemiş
    /// satırları geciken tahsilattan ve projeksiyonun planlı gelirinden düşer; gerçekleşme (hedef kartı) ve "geçmiş ay
    /// değişti" işaretleri değişmez.
    /// </summary>
    [Fact]
    public async Task DirectJob_Cancel_ScorecardOverdueAndProjectionDrop()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Teklifsiz İptal Karne"
        );

        // Kasım 2026'dan dört taksit: Kasım GECİKTİ, Aralık BEKLİYOR, Ocak ve Şubat 2027 projeksiyonda.
        var created = await client.CreateDirectJobOkAsync(
            finance,
            JobRequests.DirectJobBody(
                customer,
                "Karne iptali",
                new DateOnly(2026, 11, 2),
                "4.000,00",
                Equal,
                4,
                "2026-11"
            )
        );
        var before = await client.ScorecardOkAsync(owner);
        var overdueBefore = before.OverdueCard();
        (
            overdueBefore.Text("overdueWhole"),
            overdueBefore.GetProperty("overdueCount").GetInt32()
        ).ShouldBe(("1000", 1));
        before.ProjectionMonth("2027-01").Text("plannedWhole").ShouldBe("1000");
        before.ProjectionMonth("2027-02").Text("plannedWhole").ShouldBe("1000");

        var detail = await client.JobDetailOkAsync(owner, created.JobId());
        await client.CancelJobOkAsync(owner, detail, "Sözleşme feshedildi.");

        var after = await client.ScorecardOkAsync(owner);
        var overdueAfter = after.OverdueCard();
        (
            overdueAfter.Text("overdueWhole"),
            overdueAfter.GetProperty("overdueCount").GetInt32()
        ).ShouldBe(("0", 0));
        after.ProjectionMonth("2027-01").Text("plannedWhole").ShouldBe("0");
        after.ProjectionMonth("2027-02").Text("plannedWhole").ShouldBe("0");
        after.TargetCard().GetRawText().ShouldBe(before.TargetCard().GetRawText());
        after.FlaggedPeriods().ShouldBe(before.FlaggedPeriods());
        await factory.ShouldKeepContractSumAsync(tenant, created.JobId());
    }

    /// <summary>
    /// AC-10 (VERIFY round 1 F-5): teklifsiz işte eski sürümle gelen tamamla, iptal ve sonlandır isteği çakışma
    /// iletisini alır (0031 Req 13, 0034); iş, satırlar ve olay kaydı değişmez.
    /// </summary>
    [Fact]
    public async Task DirectJob_StaleVersion_Conflict_NothingWritten()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Teklifsiz Çakışma"
        );
        var equal = await client.CreateDirectJobOkAsync(
            owner,
            JobRequests.DirectJobBody(customer, "Eşit", factory.Today(), "2.000,00", Equal, 2)
        );
        var openEnded = await client.CreateDirectJobOkAsync(
            owner,
            JobRequests.DirectJobBody(
                customer,
                "Süresiz",
                factory.Today(),
                "1.000,00",
                OpenEnded,
                null
            )
        );
        foreach (var line in (await client.JobDetailOkAsync(owner, equal.JobId())).JobLines())
        {
            await client.CollectOkAsync(finance, line.Id(), "1.000,00", factory.Today());
        }

        var equalDetail = await client.JobDetailOkAsync(finance, equal.JobId());
        var openDetail = await client.JobDetailOkAsync(finance, openEnded.JobId());
        var linesBefore = await factory.CollectionStateAsync(tenant);
        var eventsBefore = await factory.EventCountAsync(tenant);
        var endPeriod = Period.FromDate(factory.Today()).AddMonths(2).ToString();

        var stale = new[]
        {
            (
                await client.CompleteJobAsync(
                    finance,
                    equal.JobId(),
                    JobRequests.CompleteBody(equalDetail.Version() + 1)
                ),
                "Bu iş siz işlem yaparken değişti. İş tamamlanmadı."
            ),
            (
                await client.CancelJobAsync(
                    owner,
                    equal.JobId(),
                    JobRequests.CancelBody("Eski sürüm", equalDetail.Version() + 1)
                ),
                "Bu iş siz işlem yaparken değişti. İş iptal edilmedi."
            ),
            (
                await client.EndJobAsync(
                    finance,
                    openEnded.JobId(),
                    endPeriod,
                    openDetail.Version() + 1
                ),
                "Bu iş siz işlem yaparken değişti. İş sonlandırılmadı."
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

        (await client.JobDetailOkAsync(owner, equal.JobId())).Text("status").ShouldBe("active");
        var openAfter = await client.JobDetailOkAsync(owner, openEnded.JobId());
        openAfter.Text("status").ShouldBe("active");
        openAfter.Has("endedPeriod").ShouldBeFalse();
        (await factory.CollectionStateAsync(tenant)).ShouldBe(linesBefore);
        (await factory.EventCountAsync(tenant)).ShouldBe(eventsBefore);
    }

    [Theory]
    [InlineData("", "İptal gerekçesini yazın.")]
    [InlineData("   ", "İptal gerekçesini yazın.")]
    [InlineData("501", "Gerekçe en fazla 500 karakter olabilir.")]
    public async Task DirectJob_Cancel_ReasonValidation(string reason, string message)
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Teklifsiz Gerekçe"
        );
        var created = await client.CreateDirectJobOkAsync(
            owner,
            JobRequests.DirectJobBody(customer, "Gerekçe", factory.Today(), "2.000,00", Equal, 2)
        );
        var detail = await client.JobDetailOkAsync(finance, created.JobId());
        var before = await factory.JobStateAsync(tenant);
        var text = reason == "501" ? new string('g', 501) : reason;

        using (
            var response = await client.CancelJobAsync(
                finance,
                created.JobId(),
                JobRequests.CancelBody(text, detail.Version())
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
                .ShouldBe([("reason", message)]);
        }

        (await factory.JobStateAsync(tenant)).ShouldBe(before);
        (await client.JobDetailOkAsync(finance, created.JobId()))
            .GetRawText()
            .ShouldBe(detail.GetRawText());

        // Sınır kabul: 500 karakter.
        var limit = new string('g', 500);
        (await client.CancelJobOkAsync(finance, detail, limit))
            .Text("cancelReason")
            .ShouldBe(limit);
    }

    [Fact]
    public async Task DirectJob_End_OpenEnded_LinesRemoved_SumEqualsContract()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Teklifsiz Sonlandırma"
        );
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
        detail.JobLines().Length.ShouldBe(12);
        await factory.ShouldKeepContractSumAsync(tenant, created.JobId());
        var endPeriod = month.AddMonths(2);
        var removed = (await factory.LinesOfJobAsync(tenant, created.JobId()))
            .Where(l => l.Period > endPeriod)
            .Select(l => l.Id)
            .ToList();
        removed.Count.ShouldBe(9);

        var ended = await client.EndJobOkAsync(finance, detail, endPeriod.ToString());

        ended.Text("status").ShouldBe("active");
        ended.Text("endedPeriod").ShouldBe(endPeriod.ToString());
        ended.Text("endedBy").ShouldBe(financeUser.UserName);
        ended.Text("contractAmount").ShouldBe("135000.00");
        var stored = await factory.LinesOfJobAsync(tenant, created.JobId());
        stored.Count.ShouldBe(3);
        stored.Select(l => l.Id).ShouldNotContain(id => removed.Contains(id));
        stored.ShouldAllBe(l => l.Period <= endPeriod);
        await factory.ShouldKeepContractSumAsync(tenant, created.JobId());
        (await factory.StoredJobAsync(tenant, created.JobId())).ContractAmount.ShouldBe(135_000m);

        // Olay ve Geçmiş: "Sonlandırıldı · son ay …" (0034 Req 7).
        var entry = (await factory.JobEventsAsync(tenant, created.JobId())).Last();
        entry.Type.ShouldBe(EventLogType.JobEnded);
        entry.RelatedEntityId.ShouldBeNull();
        entry.EndPeriod.ShouldBe(endPeriod);
        entry.ItemCount.ShouldBe(9);
        entry.Amount.ShouldBe(405_000m);
        entry.UserId.ShouldBe(financeUser.UserId);
        var after = await client.JobDetailOkAsync(owner, created.JobId());
        after.ShouldMatchJob(ended);
        after.EventTypes().ShouldBe(["job_opened", "job_ended"]);
        after
            .GetProperty("events")
            .EnumerateArray()
            .Last()
            .Text("endPeriod")
            .ShouldBe(endPeriod.ToString());
    }

    [Fact]
    public async Task DirectJob_Transitions_SalesAndViewer_Forbidden_NothingWritten()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Teklifsiz Yetki"
        );
        var completable = await client.CreateDirectJobOkAsync(
            owner,
            JobRequests.DirectJobBody(customer, "Tamam", factory.Today(), "1.000,00", Equal, 2)
        );
        foreach (var line in (await client.JobDetailOkAsync(owner, completable.JobId())).JobLines())
        {
            await client.CollectOkAsync(finance, line.Id(), "500,00", factory.Today());
        }

        var openEnded = await client.CreateDirectJobOkAsync(
            owner,
            JobRequests.DirectJobBody(
                customer,
                "Süresiz",
                factory.Today(),
                "45.000,00",
                OpenEnded,
                null
            )
        );
        var jobs = new List<JsonElement>();
        foreach (var id in new[] { completable.JobId(), openEnded.JobId() })
        {
            jobs.Add(await client.JobDetailOkAsync(owner, id));
        }

        var sales = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, "Satış Teklifsiz", UserRole.Sales)
        );
        var viewer = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, "Görüntüleyici Teklifsiz", UserRole.Viewer)
        );
        var endPeriod = Period.FromDate(factory.Today()).AddMonths(2).ToString();
        var before = await StateAsync(tenant);

        foreach (var session in new[] { sales, viewer })
        {
            foreach (var job in jobs)
            {
                using var complete = await client.CompleteJobAsync(
                    session,
                    job.JobId(),
                    JobRequests.CompleteBody(job.Version())
                );
                await complete.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
                using var cancel = await client.CancelJobAsync(
                    session,
                    job.JobId(),
                    JobRequests.CancelBody("Yetkisiz iptal", job.Version())
                );
                await cancel.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
                using var end = await client.EndJobAsync(
                    session,
                    job.JobId(),
                    endPeriod,
                    job.Version()
                );
                await end.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
            }

            // Rol paneli okur (Req 8).
            foreach (var job in jobs)
            {
                (await client.JobDetailOkAsync(session, job.JobId()))
                    .GetRawText()
                    .ShouldBe(job.GetRawText());
            }
        }

        (await StateAsync(tenant)).ShouldBe(before);
        foreach (var job in jobs)
        {
            (await factory.JobEventsAsync(tenant, job.JobId()))
                .Select(e => e.Type)
                .ShouldBe([EventLogType.JobOpened]);
        }

        // Yetkili rol aynı işleri kapatabilir.
        (await client.CompleteJobOkAsync(finance, jobs[0])).Text("status").ShouldBe("completed");
        (await client.EndJobOkAsync(finance, jobs[1], endPeriod))
            .Text("endedPeriod")
            .ShouldBe(endPeriod);
    }

    /// <summary>
    /// "Hiçbir şey yazılmadı": <see cref="JobRequests.JobStateAsync"/> ve işlerin sözleşme tutarı ile sonlandırma
    /// alanları.
    /// </summary>
    private async Task<string> StateAsync(TestTenant tenant)
    {
        var ended = string.Empty;
        await factory.WithTenantDbAsync(tenant, async db =>
        {
            var rows = await db.Jobs.AsNoTracking().OrderBy(j => j.Id).ToListAsync();
            ended = string.Join(
                '\n',
                rows.Select(j =>
                    string.Join(
                        '|',
                        j.Id,
                        j.ContractAmount.ToString(CultureInfo.InvariantCulture),
                        j.EndedPeriod,
                        j.EndedOn,
                        j.EndedBy
                    )
                )
            );
        });
        return $"{await factory.JobStateAsync(tenant)}\n{ended}";
    }

    private static string StripEventCount(string state) =>
        string.Join(
            '\n',
            state.Split('\n').Where(l => !l.StartsWith("olay:", StringComparison.Ordinal))
        );
}
