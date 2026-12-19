using System.Net;
using System.Text.Json;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyScorecard.WebAPI.IntegrationTests.Jobs;

/// <summary>
/// Spec 0031 — AC-7 (Req 13; plan R2): aynı işte eşzamanlı iki geçişten yalnız biri uygulanır; tamamlama ↔ tahsilatı
/// geri alma ve iptal ↔ tahsilat yarışında iki sırada da (belirlenimli kancayla: bir istek işi ya da satırı okuduktan
/// sonra bekler, diğeri tamamlanır) yalnız biri uygulanır, kaybeden kendi çakışma iletisini alır ve hiçbir şey
/// yazmaz; tahsil bekleyen satırı olan iş hiçbir sırada TAMAMLANDI olmaz. Kancasız paralel tekrarlar da aynı
/// değişmezi denetler.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class JobTransitionConcurrencyTests(ApiFactory factory)
{
    private const int Repeats = 5;

    /// <summary>Kancasız paralel tekrar sayısı (plan A-6; review round 1 F-1).</summary>
    private const int ParallelRepeats = 20;

    [Fact]
    public async Task JobTransition_ConcurrentTransitions_OneWins()
    {
        using var setup = factory.CreateClient();
        var (tenant, owner, finance, customer) = await setup.CollectionTenantAsync(
            factory,
            "Eşzamanlı Geçiş"
        );

        for (var i = 0; i < Repeats; i++)
        {
            var (quote, opened) = await setup.NewJobAsync(owner, customer, $"Yarış {i}");
            var job = await setup.CollectAllAsync(factory, finance, quote, opened);
            var clients = Enumerable.Range(0, 4).Select(_ => factory.CreateClient()).ToList();
            var responses = await Task.WhenAll(
                clients.Select(
                    (c, k) =>
                        k % 2 == 0
                            ? c.CompleteJobAsync(
                                k < 2 ? owner : finance,
                                job.JobId(),
                                JobRequests.CompleteBody(job.Version())
                            )
                            : c.CancelJobAsync(
                                k < 2 ? owner : finance,
                                job.JobId(),
                                JobRequests.CancelBody($"Yarış {k}", job.Version())
                            )
                )
            );

            responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
            foreach (var loser in responses.Where(r => r.StatusCode != HttpStatusCode.OK))
            {
                loser.StatusCode.ShouldBe(HttpStatusCode.Conflict);
                (await loser.ReadElementAsync())
                    .Text("code")
                    .ShouldBeOneOf("job.concurrency_conflict", "job.closed");
            }

            var winner = await responses
                .Single(r => r.StatusCode == HttpStatusCode.OK)
                .ReadElementAsync();
            var events = await factory.JobEventsAsync(tenant, job.JobId());
            events.Count.ShouldBe(1);
            var stored = await factory.StoredJobAsync(tenant, job.JobId());
            stored.Status.ShouldBe(
                winner.Text("status") == "completed" ? JobStatus.Completed : JobStatus.Cancelled
            );
            events[0].ToJobStatus.ShouldBe(stored.Status);
            await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
            Dispose(responses, clients);
        }
    }

    /// <summary>Geri alma önce: tamamlama işi ve satırları okuduktan sonra bekler; geri alma commit olur.</summary>
    [Fact]
    public async Task CompleteVsReverse_ReverseFirst_CompleteRejected()
    {
        using var setup = factory.CreateClient();
        var (tenant, owner, finance, customer) = await setup.CollectionTenantAsync(
            factory,
            "Tamamla Geri Al"
        );
        var gate = new Gate();
        await using var hooked = Hooked(gate, jobs: true);
        using var paused = hooked.CreateClient();

        for (var i = 0; i < Repeats; i++)
        {
            var (quote, opened) = await setup.NewJobAsync(owner, customer, $"Geri al önce {i}");
            var job = await setup.CollectAllAsync(factory, finance, quote, opened);
            var line = await setup.LineOkAsync(finance, job.JobLines()[0].Id());

            gate.Arm(tenant.OrganizationId);
            var complete = paused.CompleteJobAsync(
                owner,
                job.JobId(),
                JobRequests.CompleteBody(job.Version())
            );
            await gate.Reached;
            await setup.ReverseOkAsync(finance, line.Id(), "Yarışta geri alındı");
            gate.Release();

            using var response = await complete;
            (
                await response.ShouldBeProblemAsync(
                    HttpStatusCode.Conflict,
                    "job.concurrency_conflict"
                )
            )
                .Text("title")
                .ShouldBe("Bu iş siz işlem yaparken değişti. İş tamamlanmadı.");
            (await factory.StoredJobAsync(tenant, job.JobId())).Status.ShouldBe(JobStatus.Active);
            (await factory.JobEventsAsync(tenant, job.JobId())).ShouldBeEmpty();
            await ShouldNotBeCompletedWithOpenLineAsync(tenant, job.JobId());
            await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
        }
    }

    /// <summary>Tamamlama önce: geri alma satırı okuduktan sonra bekler; tamamlama commit olur.</summary>
    [Fact]
    public async Task CompleteVsReverse_CompleteFirst_ReverseRejected()
    {
        using var setup = factory.CreateClient();
        var (tenant, owner, finance, customer) = await setup.CollectionTenantAsync(
            factory,
            "Önce Tamamla"
        );
        var gate = new Gate();
        await using var hooked = Hooked(gate, jobs: false);
        using var paused = hooked.CreateClient();

        for (var i = 0; i < Repeats; i++)
        {
            var (quote, opened) = await setup.NewJobAsync(owner, customer, $"Tamamla önce {i}");
            var job = await setup.CollectAllAsync(factory, finance, quote, opened);
            var line = await setup.LineOkAsync(finance, job.JobLines()[0].Id());

            gate.Arm(tenant.OrganizationId);
            var reverse = paused.ReverseAsync(
                finance,
                line.Id(),
                CollectionRequests.ReverseBody("Yarışta geri al", line.Version())
            );
            await gate.Reached;
            await setup.CompleteJobOkAsync(owner, job);
            gate.Release();

            using var response = await reverse;
            await response.ShouldBeProblemAsync(
                HttpStatusCode.Conflict,
                "revenue_line.concurrency_conflict"
            );
            (await factory.StoredJobAsync(tenant, job.JobId())).Status.ShouldBe(
                JobStatus.Completed
            );
            (await factory.LinesOfJobAsync(tenant, job.JobId())).ShouldAllBe(l =>
                l.Status == RevenueLineStatus.Collected
            );
            (await factory.ReversalsAsync(tenant)).ShouldBeEmpty();
            await ShouldNotBeCompletedWithOpenLineAsync(tenant, job.JobId());
            await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
        }
    }

    /// <summary>
    /// İptal ↔ tahsilat, iki sırada: tahsilat önce commit olursa iptal (eski satır özetine dayandığı için) reddedilir;
    /// iptal önce commit olursa tahsilat reddedilir. Her iki durumda yalnız biri yazılır.
    /// </summary>
    [Fact]
    public async Task CancelVsCollect_BothOrders_OneApplies()
    {
        using var setup = factory.CreateClient();
        var (tenant, owner, finance, customer) = await setup.CollectionTenantAsync(
            factory,
            "İptal Tahsil"
        );
        var jobGate = new Gate();
        var lineGate = new Gate();
        await using var pausedJobs = Hooked(jobGate, jobs: true);
        await using var pausedLines = Hooked(lineGate, jobs: false);
        using var jobClient = pausedJobs.CreateClient();
        using var lineClient = pausedLines.CreateClient();

        for (var i = 0; i < Repeats; i++)
        {
            // Tahsilat önce.
            var (_, first) = await setup.NewJobAsync(owner, customer, $"Tahsil önce {i}");
            var line = first.JobLines()[1];
            jobGate.Arm(tenant.OrganizationId);
            var cancel = jobClient.CancelJobAsync(
                owner,
                first.JobId(),
                JobRequests.CancelBody("Yarışta iptal", first.Version())
            );
            await jobGate.Reached;
            await setup.CollectOkAsync(finance, line.Id(), "1000,00", factory.Today());
            jobGate.Release();
            using (var response = await cancel)
            {
                (
                    await response.ShouldBeProblemAsync(
                        HttpStatusCode.Conflict,
                        "job.concurrency_conflict"
                    )
                )
                    .Text("title")
                    .ShouldBe("Bu iş siz işlem yaparken değişti. İş iptal edilmedi.");
            }

            var stored = await factory.StoredJobAsync(tenant, first.JobId());
            (stored.Status, stored.CancelReason).ShouldBe((JobStatus.Active, (string?)null));
            (await factory.JobEventsAsync(tenant, first.JobId())).ShouldBeEmpty();
            (await setup.LineOkAsync(owner, line.Id())).Text("status").ShouldBe("collected");

            // İptal önce.
            var (_, second) = await setup.NewJobAsync(owner, customer, $"İptal önce {i}");
            var target = await setup.LineOkAsync(finance, second.JobLines()[1].Id());
            lineGate.Arm(tenant.OrganizationId);
            var collect = lineClient.CollectAsync(
                finance,
                target.Id(),
                CollectionRequests.CollectBody("1000,00", factory.Today(), target.Version())
            );
            await lineGate.Reached;
            await setup.CancelJobOkAsync(owner, second, "Önce iptal");
            lineGate.Release();
            using (var response = await collect)
            {
                await response.ShouldBeProblemAsync(
                    HttpStatusCode.Conflict,
                    "revenue_line.concurrency_conflict"
                );
            }

            (await factory.StoredJobAsync(tenant, second.JobId())).Status.ShouldBe(
                JobStatus.Cancelled
            );
            (await factory.LinesOfJobAsync(tenant, second.JobId())).ShouldAllBe(l =>
                l.Status == RevenueLineStatus.Pending
            );
            (await factory.LineEventsAsync(tenant, target.Id())).ShouldBeEmpty();
            var cancelEvent = (await factory.JobEventsAsync(tenant, second.JobId())).Single();
            (cancelEvent.ItemCount, cancelEvent.Amount).ShouldBe((3, 3_000m));
            await factory.ShouldKeepContractSumAsync(tenant, first.JobId());
            await factory.ShouldKeepContractSumAsync(tenant, second.JobId());
        }
    }

    /// <summary>
    /// Kancasız paralel tekrar: tamamla ve geri al aynı anda; hangi sırada sonuçlanırsa sonuçlansın tahsil bekleyen
    /// satırı olan iş TAMAMLANDI değildir ve yalnız biri uygulanır.
    /// </summary>
    [Fact]
    public async Task CompleteVsReverse_Parallel_NeverCompletedWithOpenLine()
    {
        using var setup = factory.CreateClient();
        var (tenant, owner, finance, customer) = await setup.CollectionTenantAsync(
            factory,
            "Paralel Tamamla"
        );

        for (var i = 0; i < ParallelRepeats; i++)
        {
            var (quote, opened) = await setup.NewJobAsync(owner, customer, $"Paralel {i}");
            var job = await setup.CollectAllAsync(factory, finance, quote, opened);
            var line = await setup.LineOkAsync(finance, job.JobLines()[2].Id());
            using var a = factory.CreateClient();
            using var b = factory.CreateClient();

            var responses = await Task.WhenAll(
                a.CompleteJobAsync(owner, job.JobId(), JobRequests.CompleteBody(job.Version())),
                b.ReverseAsync(
                    finance,
                    line.Id(),
                    CollectionRequests.ReverseBody("Paralel", line.Version())
                )
            );

            responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
            responses
                .Where(r => r.StatusCode != HttpStatusCode.OK)
                .ShouldAllBe(r => r.StatusCode == HttpStatusCode.Conflict);
            await ShouldNotBeCompletedWithOpenLineAsync(tenant, job.JobId());
            await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    /// <summary>
    /// Kilit tutuluyor, öteki bekliyor (review round 1 F-1): geri alma satırı yazdı (iş satırında <c>FOR SHARE</c>),
    /// commit etmeden bekler; tamamlama <c>UPDATE jobs</c>'ta kilidi bekler. Geri alma commit olunca tamamlama
    /// tahsil bekleyen satırı görür (<c>SCJ02</c>) ve reddedilir.
    /// </summary>
    [Fact]
    public async Task CompleteVsReverse_ReverseHoldsLock_CompleteWaitsAndIsRejected()
    {
        using var setup = factory.CreateClient();
        var (tenant, owner, finance, customer) = await setup.CollectionTenantAsync(
            factory,
            "Kilitli Geri Al"
        );
        var gate = new Gate();
        await using var hooked = Hooked(gate, jobs: false, afterWrite: true);
        using var paused = hooked.CreateClient();
        using var other = factory.CreateClient();

        for (var i = 0; i < Repeats; i++)
        {
            var (quote, opened) = await setup.NewJobAsync(owner, customer, $"Kilit geri al {i}");
            var job = await setup.CollectAllAsync(factory, finance, quote, opened);
            var line = await setup.LineOkAsync(finance, job.JobLines()[0].Id());

            gate.Arm(tenant.OrganizationId);
            var reverse = paused.ReverseAsync(
                finance,
                line.Id(),
                CollectionRequests.ReverseBody("Kilitli geri alma", line.Version())
            );
            await gate.Reached;
            var complete = other.CompleteJobAsync(
                owner,
                job.JobId(),
                JobRequests.CompleteBody(job.Version())
            );
            await WaitForLockWaitAsync(tenant, complete);
            gate.Release();

            using (var reversed = await reverse)
            {
                reversed.StatusCode.ShouldBe(HttpStatusCode.OK);
            }

            using (var response = await complete)
            {
                (
                    await response.ShouldBeProblemAsync(
                        HttpStatusCode.Conflict,
                        "job.concurrency_conflict"
                    )
                )
                    .Text("title")
                    .ShouldBe("Bu iş siz işlem yaparken değişti. İş tamamlanmadı.");
            }

            (await factory.StoredJobAsync(tenant, job.JobId())).Status.ShouldBe(JobStatus.Active);
            (await factory.JobEventsAsync(tenant, job.JobId())).ShouldBeEmpty();
            await ShouldNotBeCompletedWithOpenLineAsync(tenant, job.JobId());
            await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
        }
    }

    /// <summary>
    /// Kilit tutuluyor, öteki bekliyor: tamamlama işi yazdı (iş satırı kilitli), commit etmeden bekler; geri alma satır
    /// tetikleyicisinin <c>FOR SHARE</c>'inde bekler. Tamamlama commit olunca geri alma kapalı işi görür (<c>SCJ01</c>).
    /// </summary>
    [Fact]
    public async Task CompleteVsReverse_CompleteHoldsLock_ReverseWaitsAndIsRejected()
    {
        using var setup = factory.CreateClient();
        var (tenant, owner, finance, customer) = await setup.CollectionTenantAsync(
            factory,
            "Kilitli Tamamla"
        );
        var gate = new Gate();
        await using var hooked = Hooked(gate, jobs: true, afterWrite: true);
        using var paused = hooked.CreateClient();
        using var other = factory.CreateClient();

        for (var i = 0; i < Repeats; i++)
        {
            var (quote, opened) = await setup.NewJobAsync(owner, customer, $"Kilit tamamla {i}");
            var job = await setup.CollectAllAsync(factory, finance, quote, opened);
            var line = await setup.LineOkAsync(finance, job.JobLines()[0].Id());

            gate.Arm(tenant.OrganizationId);
            var complete = paused.CompleteJobAsync(
                owner,
                job.JobId(),
                JobRequests.CompleteBody(job.Version())
            );
            await gate.Reached;
            var reverse = other.ReverseAsync(
                finance,
                line.Id(),
                CollectionRequests.ReverseBody("Kilitte geri alma", line.Version())
            );
            await WaitForLockWaitAsync(tenant, reverse);
            gate.Release();

            using (var completed = await complete)
            {
                completed.StatusCode.ShouldBe(HttpStatusCode.OK);
            }

            using (var response = await reverse)
            {
                await response.ShouldBeProblemAsync(
                    HttpStatusCode.Conflict,
                    "revenue_line.concurrency_conflict"
                );
            }

            (await factory.StoredJobAsync(tenant, job.JobId())).Status.ShouldBe(
                JobStatus.Completed
            );
            (await factory.LinesOfJobAsync(tenant, job.JobId())).ShouldAllBe(l =>
                l.Status == RevenueLineStatus.Collected
            );
            (await factory.ReversalsAsync(tenant)).ShouldBeEmpty();
            (await factory.JobEventsAsync(tenant, job.JobId())).Count.ShouldBe(1);
            await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
        }
    }

    /// <summary>
    /// Kilit tutuluyor, öteki bekliyor: tahsilat satırı yazdı, commit etmeden bekler; iptal <c>UPDATE jobs</c>'ta
    /// bekler. Tahsilat commit olunca iptal, okuduğu satırlar değiştiği için (plan A-3) reddedilir; bayat özetle olay
    /// yazılmaz.
    /// </summary>
    [Fact]
    public async Task CancelVsCollect_CollectHoldsLock_CancelWaitsAndIsRejected()
    {
        using var setup = factory.CreateClient();
        var (tenant, owner, finance, customer) = await setup.CollectionTenantAsync(
            factory,
            "Kilitli Tahsil"
        );
        var gate = new Gate();
        await using var hooked = Hooked(gate, jobs: false, afterWrite: true);
        using var paused = hooked.CreateClient();
        using var other = factory.CreateClient();

        for (var i = 0; i < Repeats; i++)
        {
            var (_, opened) = await setup.NewJobAsync(owner, customer, $"Kilit tahsil {i}");
            var line = await setup.LineOkAsync(finance, opened.JobLines()[1].Id());

            gate.Arm(tenant.OrganizationId);
            var collect = paused.CollectAsync(
                finance,
                line.Id(),
                CollectionRequests.CollectBody("1000,00", factory.Today(), line.Version())
            );
            await gate.Reached;
            var cancel = other.CancelJobAsync(
                owner,
                opened.JobId(),
                JobRequests.CancelBody("Kilitte iptal", opened.Version())
            );
            await WaitForLockWaitAsync(tenant, cancel);
            gate.Release();

            using (var collected = await collect)
            {
                collected.StatusCode.ShouldBe(HttpStatusCode.OK);
            }

            using (var response = await cancel)
            {
                (
                    await response.ShouldBeProblemAsync(
                        HttpStatusCode.Conflict,
                        "job.concurrency_conflict"
                    )
                )
                    .Text("title")
                    .ShouldBe("Bu iş siz işlem yaparken değişti. İş iptal edilmedi.");
            }

            var stored = await factory.StoredJobAsync(tenant, opened.JobId());
            (stored.Status, stored.CancelReason).ShouldBe((JobStatus.Active, (string?)null));
            (await factory.JobEventsAsync(tenant, opened.JobId())).ShouldBeEmpty();
            (await setup.LineOkAsync(owner, line.Id())).Text("status").ShouldBe("collected");
            await factory.ShouldKeepContractSumAsync(tenant, opened.JobId());
        }
    }

    /// <summary>
    /// Kilit tutuluyor, öteki bekliyor: iptal işi yazdı, commit etmeden bekler; tahsilat satır tetikleyicisinin
    /// <c>FOR SHARE</c>'inde bekler. İptal commit olunca tahsilat kapalı işi görür (<c>SCJ01</c>); iptal olayı doğru
    /// özeti taşır.
    /// </summary>
    [Fact]
    public async Task CancelVsCollect_CancelHoldsLock_CollectWaitsAndIsRejected()
    {
        using var setup = factory.CreateClient();
        var (tenant, owner, finance, customer) = await setup.CollectionTenantAsync(
            factory,
            "Kilitli İptal"
        );
        var gate = new Gate();
        await using var hooked = Hooked(gate, jobs: true, afterWrite: true);
        using var paused = hooked.CreateClient();
        using var other = factory.CreateClient();

        for (var i = 0; i < Repeats; i++)
        {
            var (_, opened) = await setup.NewJobAsync(owner, customer, $"Kilit iptal {i}");
            var line = await setup.LineOkAsync(finance, opened.JobLines()[1].Id());

            gate.Arm(tenant.OrganizationId);
            var cancel = paused.CancelJobAsync(
                owner,
                opened.JobId(),
                JobRequests.CancelBody("Önce iptal, kilitte", opened.Version())
            );
            await gate.Reached;
            var collect = other.CollectAsync(
                finance,
                line.Id(),
                CollectionRequests.CollectBody("1000,00", factory.Today(), line.Version())
            );
            await WaitForLockWaitAsync(tenant, collect);
            gate.Release();

            using (var cancelled = await cancel)
            {
                cancelled.StatusCode.ShouldBe(HttpStatusCode.OK);
            }

            using (var response = await collect)
            {
                await response.ShouldBeProblemAsync(
                    HttpStatusCode.Conflict,
                    "revenue_line.concurrency_conflict"
                );
            }

            (await factory.StoredJobAsync(tenant, opened.JobId())).Status.ShouldBe(
                JobStatus.Cancelled
            );
            (await factory.LinesOfJobAsync(tenant, opened.JobId())).ShouldAllBe(l =>
                l.Status == RevenueLineStatus.Pending
            );
            (await factory.LineEventsAsync(tenant, line.Id())).ShouldBeEmpty();
            var cancelEvent = (await factory.JobEventsAsync(tenant, opened.JobId())).Single();
            (cancelEvent.ItemCount, cancelEvent.Amount).ShouldBe((3, 3_000m));
            await factory.ShouldKeepContractSumAsync(tenant, opened.JobId());
        }
    }

    /// <summary>
    /// Kancasız paralel tekrar (review round 1 F-1): iptal ve tahsilat aynı anda. Örtüşürlerse yalnız biri uygulanır;
    /// sırayla çalışırlarsa (önce tahsilat) ikisi de geçerlidir. İptal uygulandıysa olayı veritabanındaki tahsil
    /// edilmemiş satırların sayısını ve tutarını taşır.
    /// </summary>
    [Fact]
    public async Task CancelVsCollect_Parallel_CancelSummaryMatchesStoredLines()
    {
        using var setup = factory.CreateClient();
        var (tenant, owner, finance, customer) = await setup.CollectionTenantAsync(
            factory,
            "Paralel İptal"
        );

        for (var i = 0; i < ParallelRepeats; i++)
        {
            var (_, opened) = await setup.NewJobAsync(owner, customer, $"Paralel iptal {i}");
            var line = await setup.LineOkAsync(finance, opened.JobLines()[1].Id());
            using var a = factory.CreateClient();
            using var b = factory.CreateClient();

            var responses = await Task.WhenAll(
                a.CancelJobAsync(
                    owner,
                    opened.JobId(),
                    JobRequests.CancelBody("Paralel iptal", opened.Version())
                ),
                b.CollectAsync(
                    finance,
                    line.Id(),
                    CollectionRequests.CollectBody("1000,00", factory.Today(), line.Version())
                )
            );

            // Örtüşen iki işlemden yalnız biri uygulanır (kilit sırası testleri). İstekler örtüşmeden sırayla
            // çalışırsa (tahsilat commit olduktan sonra iptal satırları okur) ikisi de geçerlidir: tek satırı tahsil
            // edilmiş iş iptal edilebilir. Her iki durumda değişmez: iptal olayı veritabanındaki tahsil edilmemiş
            // satırların sayısını ve tutarını taşır; iptal işte tahsilat iptalden sonra yazılmaz.
            var ok = responses.Where(r => r.StatusCode == HttpStatusCode.OK).ToList();
            ok.ShouldNotBeEmpty();
            responses
                .Where(r => r.StatusCode != HttpStatusCode.OK)
                .ShouldAllBe(r => r.StatusCode == HttpStatusCode.Conflict);
            var stored = await factory.StoredJobAsync(tenant, opened.JobId());
            var lines = await factory.LinesOfJobAsync(tenant, opened.JobId());
            var events = await factory.JobEventsAsync(tenant, opened.JobId());
            var collected = lines.Where(l => l.Status == RevenueLineStatus.Collected).ToList();
            if (stored.Status == JobStatus.Cancelled)
            {
                var cancelEvent = events.Single();
                var open = lines.Where(l => l.Status != RevenueLineStatus.Collected).ToList();
                (cancelEvent.ItemCount, cancelEvent.Amount).ShouldBe(
                    (open.Count, open.Sum(l => l.Amount))
                );
                // İptalden sonra yazılan tahsilat yukarıdaki özet denetimini bozar (olay 3 satır, saklı açık 2).
                collected.Count.ShouldBe(ok.Count - 1);
            }
            else
            {
                stored.Status.ShouldBe(JobStatus.Active);
                ok.Count.ShouldBe(1);
                events.ShouldBeEmpty();
                collected.Count.ShouldBe(1);
            }

            await factory.ShouldKeepContractSumAsync(tenant, opened.JobId());
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    /// <summary>
    /// Kilit beklemesi gözlenene kadar bekler: veritabanında bir oturum kilit bekliyor (<c>pg_stat_activity</c>,
    /// <c>wait_event_type = 'Lock'</c>). İstek bu arada bittiyse (beklemeden) test düşer: sıralama kanıtlanmamıştır.
    /// </summary>
    private async Task WaitForLockWaitAsync(TestTenant tenant, Task<HttpResponseMessage> waiting)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            waiting.IsCompleted.ShouldBeFalse("karşı istek kilidi beklemeden bitti");
            var waiters = 0L;
            await factory.WithTenantDbAsync(tenant, async db =>
            {
                var connection = db.Database.GetDbConnection();
                await connection.OpenAsync();
                await using var command = connection.CreateCommand();
                command.CommandText =
                    "SELECT count(*) FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock'";
                waiters = (long)(await command.ExecuteScalarAsync())!;
            });
            if (waiters > 0)
            {
                return;
            }

            await Task.Delay(20);
        }

        throw new TimeoutException("Karşı istek 15 sn içinde kilit beklemeye girmedi.");
    }

    private async Task ShouldNotBeCompletedWithOpenLineAsync(TestTenant tenant, Guid jobId)
    {
        var job = await factory.StoredJobAsync(tenant, jobId);
        if (job.Status == JobStatus.Completed)
        {
            (await factory.LinesOfJobAsync(tenant, jobId)).ShouldAllBe(l =>
                l.Status == RevenueLineStatus.Collected
            );
        }
    }

    /// <summary>
    /// Kancalı uygulama: <paramref name="jobs"/> ise iş deposu, değilse satır deposu kapıda bekler (aynı veritabanı).
    /// <paramref name="afterWrite"/> yoksa geçiş/tahsilat için okuduktan sonra; varsa yazdıktan sonra, commit'ten önce
    /// (kilit tutulurken; review round 1 F-1).
    /// </summary>
    private WebApplicationFactory<Program> Hooked(Gate gate, bool jobs, bool afterWrite = false) =>
        factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                if (jobs)
                {
                    var original = services.Last(d => d.ServiceType == typeof(IJobRepository));
                    services.Remove(original);
                    services.AddScoped<IJobRepository>(provider => new GatedJobRepository(
                        (IJobRepository)
                            ActivatorUtilities.CreateInstance(
                                provider,
                                original.ImplementationType!
                            ),
                        provider.GetRequiredService<Application.Common.Security.ITenantContext>(),
                        gate,
                        afterWrite
                    ));
                }
                else
                {
                    var original = services.Last(d =>
                        d.ServiceType == typeof(IRevenueLineRepository)
                    );
                    services.Remove(original);
                    services.AddScoped<IRevenueLineRepository>(
                        provider => new GatedRevenueLineRepository(
                            (IRevenueLineRepository)
                                ActivatorUtilities.CreateInstance(
                                    provider,
                                    original.ImplementationType!
                                ),
                            provider.GetRequiredService<Application.Common.Security.ITenantContext>(),
                            gate,
                            afterWrite
                        )
                    );
                }
            })
        );

    private static void Dispose(HttpResponseMessage[] responses, List<HttpClient> clients)
    {
        foreach (var response in responses)
        {
            response.Dispose();
        }

        foreach (var client in clients)
        {
            client.Dispose();
        }
    }

    /// <summary>
    /// Tek kullanımlık bekleme kapısı: kurulduğu kurumda ilk geçen istek <see cref="Reached"/>'i bildirir ve
    /// <see cref="Release"/>'e kadar bekler (takılı kalan test 15 sn'de düşer).
    /// </summary>
    internal sealed class Gate
    {
        private readonly Lock _lock = new();
        private TaskCompletionSource _reached = New();
        private TaskCompletionSource _release = New();
        private Guid? _organizationId;

        public Task Reached => _reached.Task.WaitAsync(TimeSpan.FromSeconds(15));

        public void Arm(Guid organizationId)
        {
            lock (_lock)
            {
                _reached = New();
                _release = New();
                _organizationId = organizationId;
            }
        }

        public void Release() => _release.TrySetResult();

        public async Task PassAsync(Guid? organizationId)
        {
            TaskCompletionSource release;
            lock (_lock)
            {
                if (_organizationId is null || _organizationId != organizationId)
                {
                    return;
                }

                _organizationId = null;
                _reached.TrySetResult();
                release = _release;
            }

            await release.Task.WaitAsync(TimeSpan.FromSeconds(15));
        }

        private static TaskCompletionSource New() =>
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class GatedJobRepository(
        IJobRepository inner,
        Application.Common.Security.ITenantContext tenant,
        Gate gate,
        bool afterWrite
    ) : IJobRepository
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

        public async Task<Job?> GetForUpdateAsync(Guid jobId, CancellationToken cancellationToken)
        {
            var job = await inner.GetForUpdateAsync(jobId, cancellationToken);
            if (!afterWrite)
            {
                await gate.PassAsync(tenant.OrganizationId);
            }

            return job;
        }

        public async Task UpdateAsync(
            Job job,
            uint expectedVersion,
            CancellationToken cancellationToken
        )
        {
            await inner.UpdateAsync(job, expectedVersion, cancellationToken);
            if (afterWrite)
            {
                // İş satırı UPDATE ile kilitli, zincir transaction'ı henüz commit olmadı.
                await gate.PassAsync(tenant.OrganizationId);
            }
        }

        // Spec 0034: geri alınmış satırın dönemi aynen geçer.
        public Task<Period?> GetLastReversedPeriodAsync(
            Guid jobId,
            CancellationToken cancellationToken
        ) => inner.GetLastReversedPeriodAsync(jobId, cancellationToken);

        // Spec 0033: süresiz uzatma metotları aynen geçer.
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

    private sealed class GatedRevenueLineRepository(
        IRevenueLineRepository inner,
        Application.Common.Security.ITenantContext tenant,
        Gate gate,
        bool afterWrite
    ) : IRevenueLineRepository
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

        public async Task<CollectableLine?> GetForUpdateAsync(
            Guid id,
            CancellationToken cancellationToken
        )
        {
            var line = await inner.GetForUpdateAsync(id, cancellationToken);
            if (!afterWrite)
            {
                await gate.PassAsync(tenant.OrganizationId);
            }

            return line;
        }

        public void Add(RevenueLine remainder) => inner.Add(remainder);

        public void AddReversal(CollectionReversal reversal) => inner.AddReversal(reversal);

        public async Task UpdateAsync(
            RevenueLine line,
            uint expectedVersion,
            CancellationToken cancellationToken
        )
        {
            await inner.UpdateAsync(line, expectedVersion, cancellationToken);
            if (afterWrite)
            {
                // Satır yazıldı: tetikleyici iş satırını FOR SHARE kilitledi, transaction henüz commit olmadı.
                await gate.PassAsync(tenant.OrganizationId);
            }
        }

        public Task SaveAsync(CancellationToken cancellationToken) =>
            inner.SaveAsync(cancellationToken);
    }
}
