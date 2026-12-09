using System.Net;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0006 — AC-9 (KVKK, Req 11; plan R6): oluşturma, düzenleme ve reddedilen isteklerde teklifin konusu
/// ve notu ne uygulama loglarında (her kategori, <c>Trace</c> düzeyi) ne de hata yanıtlarında geçer.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuotePersonalDataLogTests(ApiFactory factory)
{
    [Fact]
    public async Task QuoteRequests_SubjectAndNote_NotLogged()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var personal = new List<string>();

        (string Subject, string Note) Distinct(int n)
        {
            var values = (
                $"Zebercet Kılınçarslan konusu{n} {token}",
                $"Hasta yakını Zebercet notu{n} {token}\nikinci satır"
            );
            personal.AddRange([values.Item1, values.Item2]);
            return values;
        }

        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var sales = await client.TokenForAsync(factory, factory.TenantASales);
        var finance = await client.TokenForAsync(factory, factory.TenantAFinance);
        var customerId = await client.CreateCustomerIdAsync(owner, $"KVKK Teklif Müşteri {token}");
        var errorBodies = new List<string>();

        async Task RejectedAsync(Task<HttpResponseMessage> send, HttpStatusCode status)
        {
            using var response = await send;
            response.StatusCode.ShouldBe(status);
            errorBodies.Add(await response.Content.ReadAsStringAsync());
        }

        // 1. Geçerli oluşturma.
        var v1 = Distinct(1);
        var created = await client.CreateQuoteOkAsync(
            owner,
            QuoteRequests.RequiredBody(customerId, v1.Subject).With("note", v1.Note)
        );
        var openedBySales = await client.GetQuoteOkAsync(sales, created.Id());

        // 2. Geçerli düzenleme.
        var v2 = Distinct(2);
        _ = await client.UpdateQuoteOkAsync(
            owner,
            created.Id(),
            QuoteRequests.UpdateBodyFrom(created).With("subject", v2.Subject).With("note", v2.Note)
        );

        // 3. Geçersiz oluşturma: aşırı uzun konu ve not, hatalı tutar, ileri tarih.
        var v3 = Distinct(3);
        var longSubject = v3.Subject + " " + new string('z', 200);
        var longNote = v3.Note + " " + new string('z', 2000);
        personal.AddRange([longSubject, longNote]);
        foreach (
            var invalid in new[]
            {
                QuoteRequests.RequiredBody(customerId, longSubject).With("note", v3.Note),
                QuoteRequests.RequiredBody(customerId, v3.Subject).With("note", longNote),
                QuoteRequests
                    .RequiredBody(customerId, v3.Subject, "1,250,000.50")
                    .With("note", v3.Note),
                QuoteRequests
                    .RequiredBody(customerId, v3.Subject)
                    .With("note", v3.Note)
                    .With("quoteDate", factory.Today().AddDays(1).Iso()),
            }
        )
        {
            await RejectedAsync(client.CreateQuoteAsync(owner, invalid), HttpStatusCode.BadRequest);
        }

        // 4. Eski sürümle düzenleme (çakışma).
        var v4 = Distinct(4);
        await RejectedAsync(
            client.UpdateQuoteAsync(
                sales,
                created.Id(),
                QuoteRequests
                    .UpdateBodyFrom(openedBySales)
                    .With("subject", v4.Subject)
                    .With("note", v4.Note)
            ),
            HttpStatusCode.Conflict
        );

        // 5. Yetkisiz rol, bulunamayan müşteri, sorumlu rolü.
        var v5 = Distinct(5);
        await RejectedAsync(
            client.CreateQuoteAsync(
                finance,
                QuoteRequests.RequiredBody(customerId, v5.Subject).With("note", v5.Note)
            ),
            HttpStatusCode.Forbidden
        );
        await RejectedAsync(
            client.CreateQuoteAsync(
                owner,
                QuoteRequests.RequiredBody(Guid.CreateVersion7(), v5.Subject).With("note", v5.Note)
            ),
            HttpStatusCode.NotFound
        );
        await RejectedAsync(
            client.CreateQuoteAsync(
                owner,
                QuoteRequests
                    .RequiredBody(customerId, v5.Subject)
                    .With("note", v5.Note)
                    .With("assigneeId", factory.TenantAViewer.UserId)
            ),
            HttpStatusCode.BadRequest
        );

        // 6. Konuyla arama: arama metni sorgu dizesindedir (ayırt edici parçalarla çakışmayan değer).
        var searched = $"Yağmur Tepeköylü konusu {token}";
        _ = await client.ListQuotesOkAsync(sales, search: searched);

        var logs = factory.CapturedLogs;
        var emitted = logs.Where(ConfiguredLevelAllows).ToList();
        emitted.ShouldNotBeEmpty("yapılandırılmış düzeyde en az bir satır beklenir");
        foreach (var value in new[] { searched, Uri.EscapeDataString(searched) })
        {
            emitted.ShouldNotContain(
                line => line.Contains(value, StringComparison.OrdinalIgnoreCase),
                "arama metnindeki konu uygulamanın log düzeyinde yazılmamalı"
            );
        }

        logs.ShouldContain(
            line => line.Contains("/api/quotes", StringComparison.Ordinal),
            "log yakalayıcı teklif isteklerini görmeli"
        );
        errorBodies.Count.ShouldBe(8);
        personal.Count.ShouldBe(12);
        foreach (var value in personal.Distinct(StringComparer.Ordinal))
        {
            logs.ShouldNotContain(
                line => line.Contains(value, StringComparison.OrdinalIgnoreCase),
                "konu ve not loga yazılmamalı"
            );
            errorBodies.ShouldNotContain(
                body => body.Contains(value, StringComparison.OrdinalIgnoreCase),
                "konu ve not hata yanıtına yazılmamalı"
            );
        }

        // Ayırt edici parçalar da hiçbir satırda ve hata gövdesinde yok.
        foreach (var fragment in new[] { "Kılınçarslan", "Hasta yakını", $"notu1 {token}" })
        {
            logs.ShouldNotContain(line => line.Contains(fragment, StringComparison.Ordinal));
            errorBodies.ShouldNotContain(body => body.Contains(fragment, StringComparison.Ordinal));
        }
    }

    /// <summary>
    /// Satırın (<c>"&lt;Düzey&gt; &lt;Kategori&gt;[id]: …"</c>) uygulamanın <c>Logging:LogLevel</c> ayarına göre
    /// yazılıp yazılmayacağı: en uzun kategori önekinin düzeyi, yoksa <c>Default</c> (0005 deseni).
    /// </summary>
    private bool ConfiguredLevelAllows(string line)
    {
        var space = line.IndexOf(' ', StringComparison.Ordinal);
        var bracket = line.IndexOf('[', StringComparison.Ordinal);
        if (space < 0 || bracket < space)
        {
            return true;
        }

        var level = Enum.Parse<LogLevel>(line[..space]);
        var category = line[(space + 1)..bracket];
        var section = factory
            .Services.GetRequiredService<IConfiguration>()
            .GetSection("Logging:LogLevel");
        var minimum = section
            .GetChildren()
            .Where(c =>
                c.Key != "Default"
                && (category == c.Key || category.StartsWith(c.Key + ".", StringComparison.Ordinal))
            )
            .OrderByDescending(c => c.Key.Length)
            .Select(c => c.Value)
            .FirstOrDefault()
            ?? section["Default"]
            ?? nameof(LogLevel.Information);
        return level >= Enum.Parse<LogLevel>(minimum);
    }
}
