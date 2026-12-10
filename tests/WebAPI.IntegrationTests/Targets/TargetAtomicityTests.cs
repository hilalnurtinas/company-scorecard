using System.Net;
using System.Reflection;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyScorecard.WebAPI.IntegrationTests.Targets;

/// <summary>
/// Spec 0015 — AC-8 (Req 11): hedef, tarihçe satırı ve olay tek işlemde yazılır; olay yazılamazsa hiçbiri
/// yazılmaz. Aynı dönemin (ilk kez konan hedef dahil) eşzamanlı değişikliklerinden yalnız biri uygulanır,
/// diğerleri <c>target.concurrency_conflict</c> alır; tek tarihçe satırı ve tek olay yazılır (plan R5).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class TargetAtomicityTests(ApiFactory factory)
{
    private const int Year = 2026;

    [Theory]
    [InlineData("append-throws")]
    [InlineData("insert-rejected")]
    public async Task SetTarget_EventAppendFails_NothingWritten(string failure)
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.TargetTenantAsync(factory, $"Hedef Olay {failure}");
        await client.SetTargetOkAsync(owner, Year, TargetScope.Month, 12, "450.000");
        await client.SetTargetOkAsync(owner, Year, TargetScope.Quarter, 4, "1.000.000");
        var sheet = await client.TargetYearOkAsync(owner, Year);
        var monthVersion = sheet.Month(12).Version();
        var quarterVersion = sheet.Quarter(4).Version();
        var before = await factory.TargetStateAsync(tenant);

        await using var failing = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                var original = services.Last(d => d.ServiceType == typeof(IEventLog));
                services.Remove(original);
                services.AddScoped<IEventLog>(provider => new FailingEventLog(
                    (IEventLog)
                        ActivatorUtilities.CreateInstance(provider, original.ImplementationType!),
                    failure
                ));
            })
        );
        using var failingClient = failing.CreateClient();
        var attempts = new Func<Task<HttpResponseMessage>>[]
        {
            () =>
                failingClient.SetTargetAsync(
                    owner,
                    Year,
                    TargetScope.Month,
                    12,
                    "400.000",
                    monthVersion
                ),
            () => failingClient.SetTargetAsync(owner, Year, TargetScope.Month, 1, "100.000", null),
            () => failingClient.RemoveTargetAsync(owner, Year, TargetScope.Month, 12, monthVersion),
            () =>
                failingClient.SetTargetAsync(
                    owner,
                    Year,
                    TargetScope.Quarter,
                    4,
                    "900.000",
                    quarterVersion
                ),
            () => failingClient.SetTargetAsync(owner, Year, TargetScope.Quarter, 1, "1", null),
        };
        foreach (var attempt in attempts)
        {
            using var response = await attempt();
            await response.ShouldBeProblemAsync(HttpStatusCode.InternalServerError, "server.error");
        }

        (await factory.TargetStateAsync(tenant)).ShouldBe(before);
        (await client.TargetYearOkAsync(owner, Year)).GetRawText().ShouldBe(sheet.GetRawText());

        // Yazılabildiğinde aynı değişiklik (aynı sürümle) uygulanır.
        using var ok = await client.SetTargetAsync(
            owner,
            Year,
            TargetScope.Month,
            12,
            "400.000",
            monthVersion
        );
        ok.StatusCode.ShouldBe(HttpStatusCode.OK, await ok.Content.ReadAsStringAsync());
        (await factory.TargetChangesAsync(tenant)).Count.ShouldBe(3);
        (await factory.TargetEventsAsync(tenant)).Count.ShouldBe(3);
    }

    [Fact]
    public async Task SetTarget_ConcurrentFirstSet_OneWins()
    {
        using var setup = factory.CreateClient();
        var (tenant, owner) = await setup.TargetTenantAsync(factory, "Eşzamanlı İlk Hedef");
        var periods = new (TargetScope Scope, int Index)[]
        {
            (TargetScope.Month, 1),
            (TargetScope.Month, 2),
            (TargetScope.Month, 3),
            (TargetScope.Quarter, 1),
        };

        foreach (var (scope, index) in periods)
        {
            var clients = Enumerable.Range(0, 4).Select(_ => factory.CreateClient()).ToList();
            var responses = await Task.WhenAll(
                clients.Select(
                    (c, i) =>
                        c.SetTargetAsync(owner, Year, scope, index, $"{(i + 1) * 100}.000", null)
                )
            );

            await ShouldHaveOneWinnerAsync(responses);
            var targets = (await factory.TargetsAsync(tenant))
                .Where(t => t.Scope == scope && t.Index == index)
                .ToList();
            targets.Count.ShouldBe(1);
            var changes = (await factory.TargetChangesAsync(tenant))
                .Where(c => c.TargetId == targets[0].Id)
                .ToList();
            changes.Count.ShouldBe(1);
            changes[0].Amount.ShouldBe(targets[0].Amount);
            (await factory.TargetEventsAsync(tenant))
                .Count(e => e.EntityId == targets[0].Id)
                .ShouldBe(1);
            foreach (var c in clients)
            {
                c.Dispose();
            }
        }
    }

    [Fact]
    public async Task SetTarget_ConcurrentChange_OneWins()
    {
        using var setup = factory.CreateClient();
        var (tenant, owner) = await setup.TargetTenantAsync(factory, "Eşzamanlı Değişiklik");

        foreach (var (scope, index) in new[] { (TargetScope.Month, 12), (TargetScope.Quarter, 4) })
        {
            var current = await setup.SetTargetOkAsync(owner, Year, scope, index, "450.000");
            var version = current.Version();
            var targetId = (await factory.TargetsAsync(tenant))
                .Single(t => t.Scope == scope && t.Index == index)
                .Id;
            var changesBefore = (await factory.TargetChangesAsync(tenant)).Count;
            var eventsBefore = (await factory.TargetEventsAsync(tenant)).Count;
            var clients = Enumerable.Range(0, 4).Select(_ => factory.CreateClient()).ToList();
            var responses = await Task.WhenAll(
                clients.Select(
                    (c, i) =>
                        i == 3
                            ? c.RemoveTargetAsync(owner, Year, scope, index, version)
                            : c.SetTargetAsync(
                                owner,
                                Year,
                                scope,
                                index,
                                $"{(i + 5) * 100}.000",
                                version
                            )
                )
            );

            await ShouldHaveOneWinnerAsync(responses);
            (await factory.TargetChangesAsync(tenant)).Count.ShouldBe(changesBefore + 1);
            var events = await factory.TargetEventsAsync(tenant);
            events.Count.ShouldBe(eventsBefore + 1);
            events[^1].EntityId.ShouldBe(targetId);
            foreach (var c in clients)
            {
                c.Dispose();
            }
        }
    }

    /// <summary>
    /// Review round 1 F-3: uygulama katmanındaki sürüm denetimi sıralı (zamanlamaya bağlı olmayan) isteklerle
    /// sabitlenir. (b) Boş paneli açan kullanıcı sürümsüz kaydederken arada hedef konmuşsa ezmez; (a) eski
    /// sürümle değiştirme ve kaldırma reddedilir. Her durumda hedef, tarihçe ve olay değişmez.
    /// </summary>
    [Fact]
    public async Task SetTarget_StaleOrMissingVersion_Conflict_NothingWritten()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.TargetTenantAsync(factory, "Hedef Eski Sürüm");

        // (b) A boş paneli açar (sürüm yok); B hedefi koyar; A sürümsüz kaydeder → 409.
        (await client.TargetDetailOkAsync(owner, Year, TargetScope.Month, 12))
            .OptionalVersion()
            .ShouldBeNull();
        await client.SetTargetOkAsync(owner, Year, TargetScope.Month, 12, "450.000");
        var afterB = await factory.TargetStateAsync(tenant);
        using (
            var missing = await client.SetTargetAsync(
                owner,
                Year,
                TargetScope.Month,
                12,
                "500.000",
                null
            )
        )
        {
            await missing.ShouldBeProblemAsync(
                HttpStatusCode.Conflict,
                "target.concurrency_conflict"
            );
        }

        (await factory.TargetStateAsync(tenant)).ShouldBe(afterB);

        // (a) Sürüm V ile açılır, hedef V'ye değişir; V ile değiştirme ve kaldırma → 409.
        var stale = (
            await client.TargetDetailOkAsync(owner, Year, TargetScope.Month, 12)
        ).Version();
        await client.SetTargetOkAsync(owner, Year, TargetScope.Month, 12, "600.000");
        var afterChange = await factory.TargetStateAsync(tenant);
        using (
            var put = await client.SetTargetAsync(
                owner,
                Year,
                TargetScope.Month,
                12,
                "700.000",
                stale
            )
        )
        {
            await put.ShouldBeProblemAsync(HttpStatusCode.Conflict, "target.concurrency_conflict");
        }

        using (
            var delete = await client.RemoveTargetAsync(owner, Year, TargetScope.Month, 12, stale)
        )
        {
            await delete.ShouldBeProblemAsync(
                HttpStatusCode.Conflict,
                "target.concurrency_conflict"
            );
        }

        (await factory.TargetStateAsync(tenant)).ShouldBe(afterChange);
        (await client.TargetYearOkAsync(owner, Year)).Month(12).Text("target").ShouldBe("600000");
    }

    private static async Task ShouldHaveOneWinnerAsync(HttpResponseMessage[] responses)
    {
        try
        {
            responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
            foreach (var loser in responses.Where(r => r.StatusCode != HttpStatusCode.OK))
            {
                await loser.ShouldBeProblemAsync(
                    HttpStatusCode.Conflict,
                    "target.concurrency_conflict"
                );
            }
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    /// <summary>
    /// Test-yalnız <see cref="IEventLog"/> dekoratörü: <c>append-throws</c> "Hedef değişti" eklenirken düşer;
    /// <c>insert-rejected</c> olayı var olmayan bir kullanıcıyla ekler — veritabanı (yabancı anahtar) hedef
    /// ve tarihçe satırıyla birlikte reddeder. İkisinde de zincir transaction'ının tamamı geri alınmalıdır.
    /// </summary>
    private sealed class FailingEventLog(IEventLog inner, string failure) : IEventLog
    {
        public void Append(EventLogEntry entry)
        {
            switch (failure)
            {
                case "append-throws":
                    throw new InvalidOperationException("Test: hedef olayı yazılamadı.");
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
