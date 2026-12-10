using System.Net;
using System.Reflection;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyScorecard.WebAPI.IntegrationTests.Collections;

/// <summary>
/// Spec 0012 — AC-9 (Req 11, hep-ya-hiç): satır güncellemesi, kalan satır ya da olaylardan biri
/// yazılamazsa hiçbiri yazılmaz — satır (tutar, durum, sürüm), kalan satır ve olay kaydı değişmez, Σ
/// satır = sözleşme tutarı. Sağlam uygulamayla aynı tahsilat sonra uygulanır (0011 deseni).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class CollectAtomicityTests(ApiFactory factory)
{
    [Theory]
    [InlineData("add-throws")]
    [InlineData("insert-rejected")]
    [InlineData("after-update")]
    public async Task CollectLine_RemainderInsertFails_NothingWritten(string failure)
    {
        await AssertFailureWritesNothingAsync($"Kalan Hatası {failure}", services =>
        {
            var original = services.Last(d => d.ServiceType == typeof(IRevenueLineRepository));
            services.Remove(original);
            services.AddScoped<IRevenueLineRepository>(provider => new FailingLineRepository(
                (IRevenueLineRepository)
                    ActivatorUtilities.CreateInstance(provider, original.ImplementationType!),
                failure
            ));
        });
    }

    [Theory]
    [InlineData("append-throws")]
    [InlineData("insert-rejected")]
    [InlineData("split-append-throws")]
    public async Task CollectLine_EventAppendFails_NothingWritten(string failure)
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

    /// <summary>
    /// Kendi kurumunda geçmiş dönemli bir satırı bozuk uygulamayla kısmi tahsil etmeyi dener: 500, kurumun
    /// satırları ve olay sayısı aynı, Σ korunur. Sonra sağlam uygulamayla aynı tahsilat uygulanır.
    /// </summary>
    private async Task AssertFailureWritesNothingAsync(
        string name,
        Action<IServiceCollection> configure
    )
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(factory, name);
        var (_, job) = await client.WonJobAsync(
            owner,
            customer,
            "Atomik",
            new DateOnly(2026, 11, 5),
            "1.250.000,50",
            3
        );
        var line = await client.LineOkAsync(finance, job.JobLines()[0].Id());
        var before = await factory.CollectionStateAsync(tenant);
        var today = factory.Today();

        await using var failing = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(configure)
        );
        using var failingClient = failing.CreateClient();
        using var response = await failingClient.CollectAsync(
            finance,
            line.Id(),
            CollectionRequests.CollectBody("250.000,00", today, line.Version(), "Atomik not")
        );

        await response.ShouldBeProblemAsync(HttpStatusCode.InternalServerError, "server.error");
        (await factory.CollectionStateAsync(tenant)).ShouldBe(before);
        (await client.LineOkAsync(finance, line.Id())).GetRawText().ShouldBe(line.GetRawText());
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());

        // Yazılabildiğinde aynı tahsilat (aynı sürümle) uygulanır.
        using var ok = await client.CollectAsync(
            finance,
            line.Id(),
            CollectionRequests.CollectBody("250.000,00", today, line.Version(), "Atomik not")
        );
        ok.StatusCode.ShouldBe(HttpStatusCode.OK, await ok.Content.ReadAsStringAsync());
        (await factory.LinesOfJobAsync(tenant, job.JobId()))
            .Select(l => (l.Period, l.Amount, l.Status))
            .ShouldBe([
                (new Period(2026, 11), 250_000m, RevenueLineStatus.Collected),
                (new Period(2026, 11), 166_666.83m, RevenueLineStatus.Pending),
                (new Period(2026, 12), 416_666.83m, RevenueLineStatus.Pending),
                (new Period(2027, 1), 416_666.84m, RevenueLineStatus.Pending),
            ]);
        (await factory.LineEventsAsync(tenant, line.Id()))
            .Select(e => e.Type)
            .ShouldBe([EventLogType.Collected, EventLogType.LineSplit]);
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
    }

    /// <summary>
    /// Test-yalnız <see cref="IRevenueLineRepository"/> dekoratörü: <c>add-throws</c> kalan satırı eklerken
    /// düşer; <c>insert-rejected</c> kalan satırı var olmayan bir işe bağlar — veritabanı (yabancı anahtar)
    /// satır güncellemesiyle birlikte reddeder; <c>after-update</c> satır, kalan ve olay yazıldıktan sonra
    /// düşer. Üçünde de zincir transaction'ının tamamı geri alınmalıdır.
    /// </summary>
    private sealed class FailingLineRepository(IRevenueLineRepository inner, string failure)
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

        public void Add(RevenueLine remainder)
        {
            switch (failure)
            {
                case "add-throws":
                    throw new InvalidOperationException("Test: kalan satır yazılamadı.");
                case "insert-rejected":
                    typeof(RevenueLine)
                        .GetProperty(
                            nameof(RevenueLine.JobId),
                            BindingFlags.Public | BindingFlags.Instance
                        )!
                        .SetValue(remainder, Guid.CreateVersion7());
                    break;
            }

            inner.Add(remainder);
        }

        public void AddReversal(CollectionReversal reversal) => inner.AddReversal(reversal);

        public async Task UpdateAsync(
            RevenueLine line,
            uint expectedVersion,
            CancellationToken cancellationToken
        )
        {
            await inner.UpdateAsync(line, expectedVersion, cancellationToken);
            if (failure == "after-update")
            {
                throw new InvalidOperationException("Test: satır yazıldıktan sonra düştü.");
            }
        }

        public Task SaveAsync(CancellationToken cancellationToken) =>
            inner.SaveAsync(cancellationToken);
    }

    /// <summary>
    /// Test-yalnız <see cref="IEventLog"/> dekoratörü: <c>append-throws</c> "Tahsil edildi" eklenirken düşer;
    /// <c>insert-rejected</c> satırı var olmayan bir kullanıcıyla ekler — veritabanı satır güncellemesi ve
    /// kalan satırla birlikte reddeder; <c>split-append-throws</c> "Satır bölündü" eklenirken düşer (satır,
    /// kalan ve ilk olay bu anda transaction içinde yazılmıştır).
    /// </summary>
    private sealed class FailingEventLog(IEventLog inner, string failure) : IEventLog
    {
        public void Append(EventLogEntry entry)
        {
            switch (failure)
            {
                case "append-throws":
                    throw new InvalidOperationException("Test: olay kaydı yazılamadı.");
                case "split-append-throws" when entry.Type == EventLogType.LineSplit:
                    throw new InvalidOperationException("Test: bölme olayı yazılamadı.");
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
}
