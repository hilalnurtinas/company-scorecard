using System.Net;
using System.Reflection;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0011 — AC-8 (hep-ya-hiç: iş, satır ya da olay yazılamazsa teklif değişmez, iş/satır kalmaz, sayaç
/// ilerlemez; plan R2) ve AC-9 (İŞ-NNN kurum başına, bağımsız sayaçlar, 999 → 1000, eşzamanlı kazanmalar
/// ayrı ve ardışık numara; aynı teklif iki kez kazanılamaz). Sayaç kurum genelinde olduğundan her test
/// kendi kurumunu açar. Spec 0032 — AC-8: aynı güvenceler aylık tekrarlı ve elle şablonla.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuoteWinAtomicityTests(ApiFactory factory)
{
    [Theory]
    [InlineData("throws")]
    [InlineData("insert-rejected")]
    [InlineData("after-insert")]
    public async Task WinQuote_JobInsertFails_NothingWritten(string failure)
    {
        await AssertFailureWritesNothingAsync($"İş Hatası {failure}", services =>
        {
            var original = services.Last(d => d.ServiceType == typeof(IJobRepository));
            services.Remove(original);
            services.AddScoped<IJobRepository>(provider => new FailingJobRepository(
                (IJobRepository)
                    ActivatorUtilities.CreateInstance(provider, original.ImplementationType!),
                failure
            ));
        });
    }

    [Theory]
    [InlineData("append-throws")]
    [InlineData("insert-rejected")]
    public async Task WinQuote_EventAppendFails_NothingWritten(string failure)
    {
        await AssertFailureWritesNothingAsync($"Olay Hatası {failure}", services =>
        {
            var original = services.Last(d => d.ServiceType == typeof(IEventLog));
            services.Remove(original);
            services.AddScoped<IEventLog>(provider => new FailingEventLog(
                (IEventLog)
                    ActivatorUtilities.CreateInstance(provider, original.ImplementationType!),
                failure
            ));
        });
    }

    [Fact]
    public async Task WinQuote_Numbering_PerTenantSequential()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var first = await factory.AddTenantAsync($"İş Sayaç Bir {token}", UserRole.Owner);
        var second = await factory.AddTenantAsync($"İş Sayaç İki {token}", UserRole.Sales);
        var sessions = new Dictionary<string, (string Token, Guid Customer)>
        {
            ["bir"] = await SessionAsync(client, first, token),
            ["iki"] = await SessionAsync(client, second, token),
        };
        var today = factory.Today();

        var numbers = new List<(string Org, string Number)>();
        foreach (var org in new[] { "bir", "bir", "iki", "bir", "iki" })
        {
            var (session, customer) = sessions[org];
            var sent = await client.SentAsync(session, customer, $"Sıra {org}", today, today);
            numbers.Add((org, (await client.WinOkAsync(session, sent, today)).Text("jobNumber")));
        }

        numbers
            .Where(n => n.Org == "bir")
            .Select(n => n.Number)
            .ShouldBe(["İŞ-001", "İŞ-002", "İŞ-003"]);
        numbers.Where(n => n.Org == "iki").Select(n => n.Number).ShouldBe(["İŞ-001", "İŞ-002"]);

        // 998 iş verilmiş: 999'dan sonra İŞ-1000.
        await factory.WithTenantDbAsync(first, db =>
            db.JobCounters.ExecuteUpdateAsync(s => s.SetProperty(c => c.Last, 998))
        );
        var (firstSession, firstCustomer) = sessions["bir"];
        var after = new List<string>();
        for (var i = 0; i < 2; i++)
        {
            var sent = await client.SentAsync(
                firstSession,
                firstCustomer,
                $"Bin {i}",
                today,
                today
            );
            after.Add((await client.WinOkAsync(firstSession, sent, today)).Text("jobNumber"));
        }

        after.ShouldBe(["İŞ-999", "İŞ-1000"]);
        (await factory.TenantStateAsync(second)).Counter.ShouldBe(2);
    }

    [Fact]
    public async Task WinQuote_Concurrent_DistinctNumbers()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"İş Eşzamanlı {token}", UserRole.Owner);
        var (session, customer) = await SessionAsync(client, tenant, token);
        var today = factory.Today();
        var quotes = new List<System.Text.Json.JsonElement>();
        for (var i = 0; i < 8; i++)
        {
            quotes.Add(await client.SentAsync(session, customer, $"Paralel {i}", today, today));
        }

        // Kurumun ilk işleri: sayaç satırı da aynı anda açılmaya çalışılır (ilk satır yarışı).
        var responses = await Task.WhenAll(
            quotes.Select(q =>
                client.WinQuoteAsync(
                    session,
                    q.Id(),
                    QuoteWinRequests.WinBody(today, q.Version(), QuoteWinRequests.Equal, 2)
                )
            )
        );

        var numbers = new List<string>();
        foreach (var response in responses)
        {
            using (response)
            {
                response.StatusCode.ShouldBe(
                    HttpStatusCode.OK,
                    await response.Content.ReadAsStringAsync()
                );
                numbers.Add((await response.ReadElementAsync()).Text("jobNumber"));
            }
        }

        numbers
            .Order(StringComparer.Ordinal)
            .ShouldBe(Enumerable.Range(1, 8).Select(i => $"İŞ-{i:D3}"));
        var state = await factory.TenantStateAsync(tenant);
        state.Jobs.ShouldBe(8);
        state.Lines.ShouldBe(16);
        state.Counter.ShouldBe(8);
    }

    [Fact]
    public async Task WinQuote_SameQuoteTwice_OneJob()
    {
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Aynı Teklif {token}", UserRole.Owner);
        using var setup = factory.CreateClient();
        var (session, customer) = await SessionAsync(setup, tenant, token);
        var sales = await factory.AddUserAsync(tenant, $"Satış {token}", UserRole.Sales);
        var salesSession = await setup.TokenForAsync(factory, sales);
        var today = factory.Today();

        for (var round = 0; round < 3; round++)
        {
            var sent = await setup.SentAsync(session, customer, $"Yarış {round}", today, today);
            var clients = Enumerable.Range(0, 4).Select(_ => factory.CreateClient()).ToList();
            var responses = await Task.WhenAll(
                clients.Select(
                    (c, i) =>
                        c.WinQuoteAsync(
                            i % 2 == 0 ? session : salesSession,
                            sent.Id(),
                            QuoteWinRequests.WinBody(
                                today,
                                sent.Version(),
                                QuoteWinRequests.Equal,
                                3
                            )
                        )
                )
            );

            responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
            foreach (var loser in responses.Where(r => r.StatusCode != HttpStatusCode.OK))
            {
                await loser.ShouldBeProblemAsync(
                    HttpStatusCode.Conflict,
                    "quote.concurrency_conflict"
                );
            }

            var jobs = await factory.JobsForQuoteAsync(tenant, sent.Id());
            jobs.Count.ShouldBe(1);
            jobs[0].Number.ShouldBe($"İŞ-{round + 1:D3}");
            jobs[0].Lines.Count.ShouldBe(3);
            (await factory.EventsAsync(tenant, sent.Id()))
                .Count(e => e.Type == EventLogType.Won)
                .ShouldBe(1);
            foreach (var response in responses)
            {
                response.Dispose();
            }

            foreach (var c in clients)
            {
                c.Dispose();
            }
        }

        var state = await factory.TenantStateAsync(tenant);
        state.Jobs.ShouldBe(3);
        state.Lines.ShouldBe(9);
        state.Counter.ShouldBe(3);
    }

    // Spec 0032 AC-8: iş, satır ya da olay yazılamazsa yeni şablonlarla da hiçbir şey kalmaz.
    [Theory]
    [InlineData(QuoteWinRequests.Recurring, "job:throws")]
    [InlineData(QuoteWinRequests.Recurring, "job:insert-rejected")]
    [InlineData(QuoteWinRequests.Recurring, "job:after-insert")]
    [InlineData(QuoteWinRequests.Recurring, "event:append-throws")]
    [InlineData(QuoteWinRequests.Manual, "job:throws")]
    [InlineData(QuoteWinRequests.Manual, "job:insert-rejected")]
    [InlineData(QuoteWinRequests.Manual, "job:after-insert")]
    [InlineData(QuoteWinRequests.Manual, "event:insert-rejected")]
    public async Task WinQuote_NewTemplates_JobInsertFails_NothingWritten(
        string template,
        string failure
    )
    {
        var (target, kind) = (failure.Split(':')[0], failure.Split(':')[1]);
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync(
            $"Yeni Şablon Hata {template} {failure} {token}",
            UserRole.Owner
        );
        var (session, customer) = await SessionAsync(client, tenant, token);
        var today = factory.Today();
        var sent = await client.SentAsync(session, customer, "Atomik G", today, today, "300");
        var revised = await client.RevisedAsync(session, customer, "Atomik R", today, today, "300");
        var before = await factory.TenantStateAsync(tenant);
        before.Counter.ShouldBeNull();

        await using var failing = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                if (target == "job")
                {
                    var original = services.Last(d => d.ServiceType == typeof(IJobRepository));
                    services.Remove(original);
                    services.AddScoped<IJobRepository>(provider => new FailingJobRepository(
                        (IJobRepository)
                            ActivatorUtilities.CreateInstance(
                                provider,
                                original.ImplementationType!
                            ),
                        kind
                    ));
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
                        kind
                    ));
                }
            })
        );
        using var failingClient = failing.CreateClient();
        foreach (var quote in new[] { sent, revised })
        {
            using var response = await failingClient.WinQuoteAsync(
                session,
                quote.Id(),
                NewTemplateBody(template, today, quote.Version())
            );
            await response.ShouldBeProblemAsync(HttpStatusCode.InternalServerError, "server.error");
            await factory.ShouldBeUnchangedAsync(client, session, tenant, quote, before);
        }

        // Yazılabildiğinde aynı kazanma uygulanır; numara atlanmamıştır.
        using (
            var ok = await client.WinQuoteAsync(
                session,
                sent.Id(),
                NewTemplateBody(template, today, sent.Version())
            )
        )
        {
            ok.StatusCode.ShouldBe(HttpStatusCode.OK, await ok.Content.ReadAsStringAsync());
            (await ok.ReadElementAsync()).Text("jobNumber").ShouldBe("İŞ-001");
        }

        var lines = template == QuoteWinRequests.Recurring ? 3 : 2;
        (await factory.TenantStateAsync(tenant)).ShouldBe((1, lines, before.Events + 1, (int?)1));
        var job = (await factory.JobsForQuoteAsync(tenant, sent.Id())).Single();
        job.Lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);
    }

    // Spec 0032 AC-8: aynı teklif eşzamanlı kazanmalarda yeni şablonlarla da tek iş açar.
    [Theory]
    [InlineData(QuoteWinRequests.Recurring)]
    [InlineData(QuoteWinRequests.Manual)]
    public async Task WinQuote_NewTemplates_SameQuoteTwice_OneJob(string template)
    {
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync(
            $"Aynı Teklif {template} {token}",
            UserRole.Owner
        );
        using var setup = factory.CreateClient();
        var (session, customer) = await SessionAsync(setup, tenant, token);
        var sales = await factory.AddUserAsync(tenant, $"Satış {token}", UserRole.Sales);
        var salesSession = await setup.TokenForAsync(factory, sales);
        var today = factory.Today();
        var lines = template == QuoteWinRequests.Recurring ? 3 : 2;

        for (var round = 0; round < 3; round++)
        {
            var sent = await setup.SentAsync(
                session,
                customer,
                $"Yarış {round}",
                today,
                today,
                "300"
            );
            var clients = Enumerable.Range(0, 4).Select(_ => factory.CreateClient()).ToList();
            var responses = await Task.WhenAll(
                clients.Select(
                    (c, i) =>
                        c.WinQuoteAsync(
                            i % 2 == 0 ? session : salesSession,
                            sent.Id(),
                            NewTemplateBody(template, today, sent.Version())
                        )
                )
            );

            responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
            foreach (var loser in responses.Where(r => r.StatusCode != HttpStatusCode.OK))
            {
                await loser.ShouldBeProblemAsync(
                    HttpStatusCode.Conflict,
                    "quote.concurrency_conflict"
                );
            }

            var jobs = await factory.JobsForQuoteAsync(tenant, sent.Id());
            jobs.Count.ShouldBe(1);
            jobs[0].Number.ShouldBe($"İŞ-{round + 1:D3}");
            jobs[0].Lines.Count.ShouldBe(lines);
            jobs[0].Lines.Sum(l => l.Amount).ShouldBe(jobs[0].ContractAmount);
            (await factory.EventsAsync(tenant, sent.Id()))
                .Count(e => e.Type == EventLogType.Won)
                .ShouldBe(1);
            foreach (var response in responses)
            {
                response.Dispose();
            }

            foreach (var c in clients)
            {
                c.Dispose();
            }
        }

        var state = await factory.TenantStateAsync(tenant);
        state.Jobs.ShouldBe(3);
        state.Lines.ShouldBe(3 * lines);
        state.Counter.ShouldBe(3);
    }

    /// <summary>₺300 teklif için geçerli gövde: aylık tekrarlı 3 ay ya da elle 2 satır.</summary>
    private static Dictionary<string, object?> NewTemplateBody(
        string template,
        DateOnly today,
        uint version
    ) =>
        template == QuoteWinRequests.Recurring
            ? QuoteWinRequests.WinBody(today, version, QuoteWinRequests.Recurring, 3)
            : QuoteWinRequests.ManualBody(
                today,
                version,
                (today.Month(2), "200,00"),
                (today.Month(), "100,00")
            );

    /// <summary>
    /// Kendi kurumunda (sayacı henüz yok) GÖNDERİLDİ ve REVİZYONDA teklif açar; bozuk uygulamayla
    /// kazanmayı dener: 500, teklif (durum, sürüm), iş, satır, olay ve sayaç değişmez. Sonra sağlam
    /// uygulamayla kazanma uygulanır ve kurumun ilk işi İŞ-001 olur (numara atlanmadı).
    /// </summary>
    private async Task AssertFailureWritesNothingAsync(
        string name,
        Action<IServiceCollection> configure
    )
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"{name} {token}", UserRole.Owner);
        var (session, customer) = await SessionAsync(client, tenant, token);
        var today = factory.Today();
        var sent = await client.SentAsync(session, customer, "Atomik G", today, today, "300");
        var revised = await client.RevisedAsync(session, customer, "Atomik R", today, today, "90");
        var before = await factory.TenantStateAsync(tenant);
        before.Counter.ShouldBeNull();

        await using var failing = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(configure)
        );
        using var failingClient = failing.CreateClient();
        foreach (var quote in new[] { sent, revised })
        {
            using var response = await failingClient.WinQuoteAsync(
                session,
                quote.Id(),
                QuoteWinRequests.WinBody(today, quote.Version(), QuoteWinRequests.Equal, 3)
            );
            await response.ShouldBeProblemAsync(HttpStatusCode.InternalServerError, "server.error");
            await factory.ShouldBeUnchangedAsync(client, session, tenant, quote, before);
        }

        // Yazılabildiğinde aynı kazanma uygulanır; numara atlanmamıştır.
        (await client.WinOkAsync(session, sent, today, QuoteWinRequests.Equal, 3))
            .Text("jobNumber")
            .ShouldBe("İŞ-001");
        var after = await factory.TenantStateAsync(tenant);
        after.ShouldBe((1, 3, before.Events + 1, (int?)1));
    }

    private async Task<(string Token, Guid Customer)> SessionAsync(
        HttpClient client,
        TestTenant tenant,
        string token
    )
    {
        var session = await client.TokenForAsync(factory, tenant);
        return (session, await client.CreateCustomerIdAsync(session, $"Müşteri {token}"));
    }

    /// <summary>
    /// Test-yalnız <see cref="IJobRepository"/> dekoratörü: <c>throws</c> sayaca dokunmadan düşer;
    /// <c>insert-rejected</c> işi var olmayan bir müşteriyle ekler — veritabanı (yabancı anahtar) reddeder,
    /// sayaç artırılmış olur; <c>after-insert</c> iş ve satırlar yazıldıktan sonra düşer. Üçünde de zincir
    /// transaction'ının tamamı geri alınmalıdır.
    /// </summary>
    private sealed class FailingJobRepository(IJobRepository inner, string failure) : IJobRepository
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

            var job = await inner.AddWithNextNumberAsync(
                organizationId,
                number =>
                {
                    var created = create(number);
                    if (failure == "insert-rejected")
                    {
                        typeof(Job)
                            .GetProperty(
                                nameof(Job.CustomerId),
                                BindingFlags.Public | BindingFlags.Instance
                            )!
                            .SetValue(created, Guid.CreateVersion7());
                    }

                    return created;
                },
                cancellationToken
            );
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

        // Spec 0031: iş geçişi metotları aynen geçer (bu test yalnız kazanmayı sınar).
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

    /// <summary>
    /// Test-yalnız <see cref="IEventLog"/> dekoratörü (0007 deseni): <c>append-throws</c> eklemede düşer
    /// (iş ve satırlar bu anda yazılmıştır); <c>insert-rejected</c> satırı var olmayan bir kullanıcıyla ekler
    /// — veritabanı teklif kaydıyla birlikte reddeder.
    /// </summary>
    private sealed class FailingEventLog(IEventLog inner, string failure) : IEventLog
    {
        public void Append(EventLogEntry entry)
        {
            if (failure == "append-throws")
            {
                throw new InvalidOperationException("Test: olay kaydı yazılamadı.");
            }

            typeof(EventLogEntry)
                .GetProperty(
                    nameof(EventLogEntry.UserId),
                    BindingFlags.Public | BindingFlags.Instance
                )!
                .SetValue(entry, Guid.CreateVersion7());
            inner.Append(entry);
        }

        public Task<IReadOnlyList<EventLogView>> ListForQuoteAsync(
            Guid quoteId,
            CancellationToken cancellationToken
        ) => inner.ListForQuoteAsync(quoteId, cancellationToken);
    }
}
