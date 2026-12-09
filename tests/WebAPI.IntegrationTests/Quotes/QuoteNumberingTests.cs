using System.Net;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0006 — AC-2: <c>TKF-YYYY-NNN</c> kurum ve yıl başına 001'den boşluksuz. Sayaç kurum genelinde
/// olduğundan her test kendi kurumunu açar (paylaşılan kurumların sayaçlarına dokunmaz).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuoteNumberingTests(ApiFactory factory)
{
    [Fact]
    public async Task CreateQuote_TwoOrgs_IndependentCounters()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var first = await factory.AddTenantAsync($"Sayaç Bir {token}", UserRole.Owner);
        var second = await factory.AddTenantAsync($"Sayaç İki {token}", UserRole.Sales);
        var firstSession = await client.TokenForAsync(factory, first);
        var secondSession = await client.TokenForAsync(factory, second);
        var firstCustomer = await client.CreateCustomerIdAsync(firstSession, $"Bir {token}");
        var secondCustomer = await client.CreateCustomerIdAsync(secondSession, $"İki {token}");
        var year = factory.Year();

        var numbers = new List<(string Org, string Number)>();
        foreach (
            var (org, session, customer) in new[]
            {
                ("bir", firstSession, firstCustomer),
                ("bir", firstSession, firstCustomer),
                ("iki", secondSession, secondCustomer),
                ("bir", firstSession, firstCustomer),
                ("iki", secondSession, secondCustomer),
            }
        )
        {
            var quote = await client.CreateQuoteOkAsync(
                session,
                QuoteRequests.RequiredBody(customer, $"Sayaç {org} {token}")
            );
            numbers.Add((org, quote.Number()));
        }

        numbers
            .Where(n => n.Org == "bir")
            .Select(n => n.Number)
            .ShouldBe([$"TKF-{year}-001", $"TKF-{year}-002", $"TKF-{year}-003"]);
        numbers
            .Where(n => n.Org == "iki")
            .Select(n => n.Number)
            .ShouldBe([$"TKF-{year}-001", $"TKF-{year}-002"]);
        (await client.ListQuotesOkAsync(firstSession))
            .Numbers()
            .ShouldBe([$"TKF-{year}-003", $"TKF-{year}-002", $"TKF-{year}-001"]);
        (await client.ListQuotesOkAsync(secondSession))
            .Numbers()
            .ShouldBe([$"TKF-{year}-002", $"TKF-{year}-001"]);
    }

    /// <summary>
    /// Yıl, oluşturma anının İstanbul takvimindeki yılıdır; teklif tarihinin yılı değil. Bu test kendi
    /// saatiyle (<see cref="FakeTimeProvider"/>) ayrı bir uygulama örneği açar: paylaşılan saat ileri
    /// alınmaz, başka testlerin "bugün"ü değişmez. Veritabanı aynıdır; kurum teste özgüdür.
    /// </summary>
    [Fact]
    public async Task CreateQuote_YearBoundary_ResetsAndUsesCreationYear()
    {
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Yılbaşı {token}", UserRole.Owner);

        // 2026-12-31 23:59 İstanbul = 20:59 UTC.
        var clock = new FakeTimeProvider(
            new DateTimeOffset(2026, 12, 31, 20, 59, 0, TimeSpan.Zero)
        );
        using var app = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
            })
        );
        using var client = app.CreateClient();
        var session = await client.TokenForAsync(factory, tenant);
        var customerId = await client.CreateCustomerIdAsync(session, $"Yılbaşı Müşteri {token}");

        var lastMinute = await client.CreateQuoteOkAsync(
            session,
            QuoteRequests.RequiredBody(customerId, $"Son dakika {token}")
        );
        lastMinute.Number().ShouldBe("TKF-2026-001");
        lastMinute.Text("quoteDate").ShouldBe("2026-12-31");

        // 2027-01-01 00:00 İstanbul (UTC'de hâlâ 2026-12-31 21:00): yeni yılın 001'i.
        clock.Advance(TimeSpan.FromMinutes(1));
        var newYear = await client.CreateQuoteOkAsync(
            session,
            QuoteRequests
                .RequiredBody(customerId, $"Aralık tarihli {token}")
                .With("quoteDate", "2026-12-31")
        );
        newYear.Number().ShouldBe("TKF-2027-001");
        newYear.Text("quoteDate").ShouldBe("2026-12-31");

        var december = await client.CreateQuoteOkAsync(
            session,
            QuoteRequests
                .RequiredBody(customerId, $"Aralık ortası {token}")
                .With("quoteDate", "2026-12-15")
        );
        december.Number().ShouldBe("TKF-2027-002");
        var defaulted = await client.CreateQuoteOkAsync(
            session,
            QuoteRequests.RequiredBody(customerId, $"Yeni yıl {token}")
        );
        defaulted.Number().ShouldBe("TKF-2027-003");
        defaulted.Text("quoteDate").ShouldBe("2027-01-01");

        // Eski yılın numarası değişmedi.
        (await client.GetQuoteOkAsync(session, lastMinute.Id())).Number().ShouldBe("TKF-2026-001");
    }

    [Fact]
    public async Task CreateQuote_After999_Is1000()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Bin {token}", UserRole.Owner);
        var session = await client.TokenForAsync(factory, tenant);
        var customerId = await client.CreateCustomerIdAsync(session, $"Bin Müşteri {token}");
        var year = factory.Year();
        var first = await client.CreateQuoteOkAsync(
            session,
            QuoteRequests.RequiredBody(customerId, $"İlk {token}")
        );
        first.Number().ShouldBe($"TKF-{year}-001");

        // Yılın 998 teklifi verilmiş: sayacı kurumun kendi kiracı bağlamıyla ileri al.
        await factory.WithTenantDbAsync(tenant, db =>
            db.QuoteCounters.Where(c => c.Year == year)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.Last, 998))
        );

        var numbers = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            var quote = await client.CreateQuoteOkAsync(
                session,
                QuoteRequests.RequiredBody(customerId, $"Sıra {i} {token}")
            );
            numbers.Add(quote.Number());
        }

        numbers.ShouldBe([$"TKF-{year}-999", $"TKF-{year}-1000", $"TKF-{year}-1001"]);
        var found = await client.ListQuotesOkAsync(session, search: $"tkf-{year}-1000");
        found.Numbers().ShouldBe([$"TKF-{year}-1000"]);
    }

    [Fact]
    public async Task CreateQuote_Concurrent_DistinctConsecutive()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Eşzamanlı {token}", UserRole.Owner);
        var session = await client.TokenForAsync(factory, tenant);
        var customerId = await client.CreateCustomerIdAsync(session, $"Eşzamanlı Müşteri {token}");
        var year = factory.Year();

        // Yılın ilk teklifleri: sayaç satırı da aynı anda açılmaya çalışılır (ilk satır yarışı).
        var responses = await Task.WhenAll(
            Enumerable
                .Range(1, 10)
                .Select(i =>
                    client.CreateQuoteAsync(
                        session,
                        QuoteRequests.RequiredBody(customerId, $"Paralel {i} {token}")
                    )
                )
        );

        var numbers = new List<string>();
        foreach (var response in responses)
        {
            using (response)
            {
                response.StatusCode.ShouldBe(
                    HttpStatusCode.Created,
                    await response.Content.ReadAsStringAsync()
                );
                numbers.Add((await response.ReadElementAsync()).Number());
            }
        }

        numbers
            .Order(StringComparer.Ordinal)
            .ShouldBe(Enumerable.Range(1, 10).Select(n => $"TKF-{year}-{n:000}"));
        var next = await client.CreateQuoteOkAsync(
            session,
            QuoteRequests.RequiredBody(customerId, $"Sonraki {token}")
        );
        next.Number().ShouldBe($"TKF-{year}-011");
        (await client.ListQuotesOkAsync(session)).Total().ShouldBe(11);
        await factory.WithTenantDbAsync(tenant, async db =>
        {
            (await db.QuoteCounters.SingleAsync(c => c.Year == year)).Last.ShouldBe(11);
            (await db.QuoteRevisions.CountAsync()).ShouldBe(11);
        });
    }
}
