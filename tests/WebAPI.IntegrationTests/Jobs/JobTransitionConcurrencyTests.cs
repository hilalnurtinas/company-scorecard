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

        for (var i = 0; i < 10; i++)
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
    /// Kancalı uygulama: <paramref name="jobs"/> ise iş deposu, değilse satır deposu geçiş/tahsilat için okuduktan
    /// sonra kapıda bekler (aynı veritabanı).
    /// </summary>
    private WebApplicationFactory<Program> Hooked(Gate gate, bool jobs) =>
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
                        gate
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
                            gate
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
        Gate gate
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

        public async Task<Job?> GetForUpdateAsync(Guid jobId, CancellationToken cancellationToken)
        {
            var job = await inner.GetForUpdateAsync(jobId, cancellationToken);
            await gate.PassAsync(tenant.OrganizationId);
            return job;
        }

        public Task UpdateAsync(
            Job job,
            uint expectedVersion,
            CancellationToken cancellationToken
        ) => inner.UpdateAsync(job, expectedVersion, cancellationToken);
    }

    private sealed class GatedRevenueLineRepository(
        IRevenueLineRepository inner,
        Application.Common.Security.ITenantContext tenant,
        Gate gate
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
            await gate.PassAsync(tenant.OrganizationId);
            return line;
        }

        public void Add(RevenueLine remainder) => inner.Add(remainder);

        public void AddReversal(CollectionReversal reversal) => inner.AddReversal(reversal);

        public Task UpdateAsync(
            RevenueLine line,
            uint expectedVersion,
            CancellationToken cancellationToken
        ) => inner.UpdateAsync(line, expectedVersion, cancellationToken);

        public Task SaveAsync(CancellationToken cancellationToken) =>
            inner.SaveAsync(cancellationToken);
    }
}
