using System.Net;
using System.Reflection;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.TestSupport.Import;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyScorecard.WebAPI.IntegrationTests.Imports;

/// <summary>
/// Spec 0022 — AC-3, plan R3 (review 1 L-3): numaralar ayrılıp teklifler eklendikten sonra gönderim kaydı düşerse
/// zincir transaction'ı geri alınır: teklif, olay ve sayaç artışı kalmaz (sonraki olağan teklif 001 alır).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuoteImportRollbackTests(ApiFactory factory)
{
    [Fact]
    public async Task FailureAfterNumbersReserved_RollsBackQuotesEventsAndCounter()
    {
        using var failing = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                var descriptor = services.Single(d => d.ServiceType == typeof(IQuoteRepository));
                var inner = descriptor.ImplementationType!;
                services.Remove(descriptor);
                services.AddScoped(inner);
                services.AddScoped(sp =>
                    FailingSave.Wrap((IQuoteRepository)sp.GetRequiredService(inner))
                );
            })
        );
        using var client = failing.CreateClient();
        var tenant = await factory.AddTenantAsync(
            $"Teklif Aktarım Geri Alma {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        var owner = await client.TokenForAsync(factory, tenant);
        var customer = await client.CreateCustomerOkAsync(
            owner,
            new { title = "Geri Alma Müşteri" }
        );

        using var response = await client.PostQuoteFileAsync(
            "/api/quote-imports",
            owner,
            XlsxBuilder.Build([
                QuoteImportTests.Headers,
                ["Geri Alma Müşteri", "Konu", "1.000", "01.12.2026"],
            ])
        );

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        var (quotes, imports) = (0, 0);
        await factory.WithTenantDbAsync(tenant, async db =>
        {
            quotes = await db.Quotes.CountAsync();
            imports = await db.EventLog.CountAsync(e => e.EntityType == "quote_import");
        });
        quotes.ShouldBe(0);
        imports.ShouldBe(0);

        using var normal = factory.CreateClient();
        var next = await normal.DraftAsync(
            owner,
            customer.Id(),
            "Sonraki",
            new DateOnly(2026, 12, 1)
        );
        next.GetProperty("number").GetString().ShouldBe("TKF-2026-001");
    }

    /// <summary>Depoyu sarar; yalnız toplu gönderimin ikinci kaydı (<c>SaveTrackedAsync</c>) düşer.</summary>
    public class FailingSave : DispatchProxy
    {
        private IQuoteRepository inner = null!;

        public static IQuoteRepository Wrap(IQuoteRepository inner)
        {
            var proxy = Create<IQuoteRepository, FailingSave>();
            ((FailingSave)(object)proxy).inner = inner;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod!.Name == nameof(IQuoteRepository.SaveTrackedAsync)
                ? Task.FromException(new InvalidOperationException("Test: gönderim kaydı düştü."))
                : targetMethod.Invoke(inner, args);
    }
}
