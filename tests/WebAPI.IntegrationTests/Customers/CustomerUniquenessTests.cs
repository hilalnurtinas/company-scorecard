using System.Net;
using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CompanyScorecard.WebAPI.IntegrationTests.Customers;

/// <summary>Spec 0005 — AC-3: kurum içinde unvan benzersizliği (Türkçe harf kuralları, boşluk, yarış).</summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class CustomerUniquenessTests(ApiFactory factory)
{
    private const string DuplicateTitle = "customer.duplicate_title";

    /// <summary>{t} = belirteç, {T} = belirtecin büyük harfi.</summary>
    [Theory]
    [InlineData("İlgaz Yapı {t}", "ilgaz yapı {t}")]
    [InlineData("İlgaz Yapı {t}", "İLGAZ YAPI {T}")]
    [InlineData("Irmak Lojistik {t}", "IRMAK LOJİSTİK {T}")]
    [InlineData("Irmak Lojistik {t}", "ırmak lojistik {t}")]
    [InlineData("Boreas Ltd. {t}", "  Boreas Ltd. {t}  ")]
    [InlineData("Boreas Ltd. {t}", "Boreas   Ltd.  {t}")]
    [InlineData("Boreas Ltd. {t}", "BOREAS LTD. {T}")]
    public async Task CreateCustomer_SameTitleVariants_Conflict(string original, string variant)
    {
        using var client = factory.CreateClient();
        var session = await client.TokenForAsync(factory, factory.TenantA);
        var token = CustomerRequests.NewToken();
        var originalTitle = Fill(original, token);
        var existing = await client.CreateCustomerOkAsync(session, new { title = originalTitle });

        var sales = await client.TokenForAsync(factory, factory.TenantASales);
        using var response = await client.CreateCustomerAsync(
            sales,
            new { title = Fill(variant, token), contactName = "Başka Kişi" }
        );

        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, DuplicateTitle);
        problem.GetProperty("existingCustomerId").GetGuid().ShouldBe(existing.Id());
        problem.GetProperty("existingTitle").GetString().ShouldBe(originalTitle);
        problem.GetProperty("title").GetString().ShouldBe("Bu unvanla bir müşteri zaten var.");
        (await client.ListCustomersOkAsync(session, search: token)).Total().ShouldBe(1);
    }

    [Fact]
    public async Task CreateCustomer_PunctuationDiffers_Created()
    {
        using var client = factory.CreateClient();
        var session = await client.TokenForAsync(factory, factory.TenantA);
        var token = CustomerRequests.NewToken();

        var withDot = await client.CreateCustomerOkAsync(
            session,
            new { title = $"Vega {token} Ltd." }
        );
        var withoutDot = await client.CreateCustomerOkAsync(
            session,
            new { title = $"Vega {token} Ltd" }
        );

        withoutDot.Id().ShouldNotBe(withDot.Id());
        var page = await client.ListCustomersOkAsync(session, search: token);
        page.Total().ShouldBe(2);
        page.Titles().ShouldBe([$"Vega {token} Ltd", $"Vega {token} Ltd."], ignoreOrder: true);
    }

    [Fact]
    public async Task CreateCustomer_SameTitleOtherOrg_Created()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var title = $"Ortak Unvan {token}";
        var tenantB = await client.TokenForAsync(factory, factory.TenantB);
        var other = await client.CreateCustomerOkAsync(tenantB, new { title });

        var tenantA = await client.TokenForAsync(factory, factory.TenantA);
        using var response = await client.CreateCustomerAsync(tenantA, new { title });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldNotContain(other.Id().ToString());
        var created = await response.ReadElementAsync();
        created.Id().ShouldNotBe(other.Id());
        var pageA = await client.ListCustomersOkAsync(tenantA, search: token);
        pageA.Total().ShouldBe(1);
        pageA.GetProperty("items")[0].Id().ShouldBe(created.Id());
    }

    /// <summary>
    /// Olasılıksal: paralel istekler ön kontrolü her koşuda birlikte geçmeyebilir. Benzersiz indeksin
    /// deterministik güvencesi <see cref="CreateCustomer_UniqueIndexViolation_TranslatedToDuplicate"/>
    /// testidir (VERIFY round 1 F-2).
    /// </summary>
    [Fact]
    public async Task CreateCustomer_ConcurrentSameTitle_OneWins()
    {
        const int parallel = 8;
        using var client = factory.CreateClient();
        var session = await client.TokenForAsync(factory, factory.TenantA);
        var token = CustomerRequests.NewToken();
        var title = $"Yarış Kart {token}";

        var responses = await Task.WhenAll(
            Enumerable
                .Range(0, parallel)
                .Select(_ => client.CreateCustomerAsync(session, new { title }))
        );

        try
        {
            responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
            var winner = await responses
                .Single(r => r.StatusCode == HttpStatusCode.Created)
                .ReadElementAsync();
            foreach (var loser in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
            {
                var problem = await loser.ShouldBeProblemAsync(
                    HttpStatusCode.Conflict,
                    DuplicateTitle
                );
                problem.GetProperty("existingCustomerId").GetGuid().ShouldBe(winner.Id());
            }

            (await client.ListCustomersOkAsync(session, search: token)).Total().ShouldBe(1);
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
    /// Risk R2'nin son sözü: ön kontrolü atlayan bir ekleme veritabanı benzersiz indeksine takılır ve
    /// aynı 409 istisnasına (mevcut kartın kimliği ve unvanıyla) çevrilir.
    /// </summary>
    [Fact]
    public async Task CreateCustomer_UniqueIndexViolation_TranslatedToDuplicate()
    {
        using var client = factory.CreateClient();
        var session = await client.TokenForAsync(factory, factory.TenantA);
        var token = CustomerRequests.NewToken();
        var existing = await client.CreateCustomerOkAsync(
            session,
            new { title = $"İndeks Kart {token}" }
        );

        var tenant = new FixedTenantContext(factory.TenantA.OrganizationId, factory.TenantA.UserId);
        using var app = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ITenantContext>();
                services.AddScoped<ITenantContext>(_ => tenant);
            })
        );
        await using var scope = app.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<ICustomerRepository>();
        var duplicate = Customer.Create(
            factory.TenantA.OrganizationId,
            $"İNDEKS KART {token.ToUpperInvariant()}",
            null,
            null,
            null,
            null,
            factory.Clock.GetUtcNow()
        );

        var exception = await Should.ThrowAsync<DuplicateCustomerTitleException>(() =>
            repository.AddAsync(duplicate, CancellationToken.None)
        );

        exception.ExistingCustomerId.ShouldBe(existing.Id());
        exception.ExistingTitle.ShouldBe($"İndeks Kart {token}");
        (await client.ListCustomersOkAsync(session, search: token)).Total().ShouldBe(1);
    }

    private static string Fill(string template, string token) =>
        template
            .Replace("{t}", token, StringComparison.Ordinal)
            .Replace("{T}", token.ToUpperInvariant(), StringComparison.Ordinal);

    private sealed record FixedTenantContext(Guid? OrganizationId, Guid? UserId) : ITenantContext;
}
