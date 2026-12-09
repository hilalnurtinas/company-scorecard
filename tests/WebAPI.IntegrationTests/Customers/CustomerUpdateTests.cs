using System.Net;
using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CompanyScorecard.WebAPI.IntegrationTests.Customers;

/// <summary>Spec 0005 — AC-4 (düzenleme, unvan çakışması) ve AC-5 (iyimser kilit).</summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class CustomerUpdateTests(ApiFactory factory)
{
    [Fact]
    public async Task UpdateCustomer_AllFields_Saved()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var created = await client.CreateCustomerOkAsync(
            owner,
            new
            {
                title = $"Eski Unvan {token}",
                contactName = "Eski Kişi",
                email = "eski@ornek.example",
                phone = "0212 555 00 00",
                tags = new[] { "eski" },
            }
        );

        foreach (var (user, round) in new[] { (factory.TenantA, 1), (factory.TenantASales, 2) })
        {
            var session = await client.TokenForAsync(factory, user);
            var current = await client.GetCustomerOkAsync(session, created.Id());
            using var response = await client.UpdateCustomerAsync(
                session,
                created.Id(),
                new
                {
                    title = $"  Yeni   Unvan {round} {token} ",
                    contactName = $" Yeni  Kişi {round} ",
                    email = $"yeni{round}@ornek.example",
                    phone = $"+90 (216) 555 0{round} 0{round}",
                    tags = new[] { $"yeni{round}", $"YENİ{round}", "ortak" },
                    version = current.Version(),
                }
            );

            response.StatusCode.ShouldBe(
                HttpStatusCode.OK,
                await response.Content.ReadAsStringAsync()
            );
            var updated = await response.ReadElementAsync();
            var stored = await client.GetCustomerOkAsync(session, created.Id());
            foreach (var customer in new[] { updated, stored })
            {
                customer.Id().ShouldBe(created.Id());
                customer.GetProperty("title").GetString().ShouldBe($"Yeni Unvan {round} {token}");
                customer.OptionalString("contactName").ShouldBe($"Yeni Kişi {round}");
                customer.OptionalString("email").ShouldBe($"yeni{round}@ornek.example");
                customer.OptionalString("phone").ShouldBe($"+90 (216) 555 0{round} 0{round}");
                customer.Tags().ShouldBe([$"yeni{round}", "ortak"]);
            }

            updated.Version().ShouldNotBe(current.Version());
            stored.Version().ShouldBe(updated.Version());
        }

        // Bir alanı boşaltmak "girilmemiş" yapar.
        var latest = await client.GetCustomerOkAsync(owner, created.Id());
        using var cleared = await client.UpdateCustomerAsync(
            owner,
            created.Id(),
            new
            {
                title = $"Yeni Unvan 2 {token}",
                contactName = "   ",
                version = latest.Version(),
            }
        );
        cleared.StatusCode.ShouldBe(HttpStatusCode.OK);
        var after = await client.GetCustomerOkAsync(owner, created.Id());
        after.OptionalString("contactName").ShouldBeNull();
        after.OptionalString("email").ShouldBeNull();
        after.OptionalString("phone").ShouldBeNull();
        after.Tags().ShouldBeEmpty();
        (await client.ListCustomersOkAsync(owner, search: token)).Total().ShouldBe(1);
    }

    [Fact]
    public async Task UpdateCustomer_KeepOwnTitle_Saved()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var session = await client.TokenForAsync(factory, factory.TenantASales);
        var title = $"İlgaz Kendi {token}";
        var created = await client.CreateCustomerOkAsync(session, new { title });

        // Aynı unvan, farklı yazılış (Türkçe büyük harf + fazla boşluk) da kartın kendisidir.
        foreach (var sameTitle in new[] { title, $"  İLGAZ   KENDİ {token.ToUpperInvariant()} " })
        {
            var current = await client.GetCustomerOkAsync(session, created.Id());
            using var response = await client.UpdateCustomerAsync(
                session,
                created.Id(),
                new
                {
                    title = sameTitle,
                    contactName = $"Kişi {sameTitle.Length}",
                    version = current.Version(),
                }
            );

            response.StatusCode.ShouldBe(
                HttpStatusCode.OK,
                await response.Content.ReadAsStringAsync()
            );
        }

        var stored = await client.GetCustomerOkAsync(session, created.Id());
        stored.GetProperty("title").GetString().ShouldBe($"İLGAZ KENDİ {token.ToUpperInvariant()}");
        (await client.ListCustomersOkAsync(session, search: token)).Total().ShouldBe(1);
    }

    [Fact]
    public async Task UpdateCustomer_OtherCustomersTitle_Conflict()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var session = await client.TokenForAsync(factory, factory.TenantA);
        var first = await client.CreateCustomerOkAsync(
            session,
            new { title = $"İnci Bir {token}" }
        );
        var second = await client.CreateCustomerOkAsync(
            session,
            new { title = $"İnci İki {token}", contactName = "İkinci Kişi" }
        );

        using var response = await client.UpdateCustomerAsync(
            session,
            second.Id(),
            new
            {
                title = $"inci bir {token}",
                contactName = "Değişmemeli",
                version = second.Version(),
            }
        );

        var problem = await response.ShouldBeProblemAsync(
            HttpStatusCode.Conflict,
            "customer.duplicate_title"
        );
        problem.GetProperty("existingCustomerId").GetGuid().ShouldBe(first.Id());
        problem.GetProperty("existingTitle").GetString().ShouldBe($"İnci Bir {token}");
        var stored = await client.GetCustomerOkAsync(session, second.Id());
        stored.GetProperty("title").GetString().ShouldBe($"İnci İki {token}");
        stored.OptionalString("contactName").ShouldBe("İkinci Kişi");
        stored.Version().ShouldBe(second.Version());
    }

    [Fact]
    public async Task UpdateCustomer_StaleVersion_ConflictAndFirstKept()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var sales = await client.TokenForAsync(factory, factory.TenantASales);
        var created = await client.CreateCustomerOkAsync(
            owner,
            new { title = $"Çakışma Kart {token}", contactName = "İlk Hal" }
        );

        // İki kullanıcı kartı aynı sürümle açar.
        var openedByOwner = await client.GetCustomerOkAsync(owner, created.Id());
        var openedBySales = await client.GetCustomerOkAsync(sales, created.Id());
        openedBySales.Version().ShouldBe(openedByOwner.Version());

        using var first = await client.UpdateCustomerAsync(
            owner,
            created.Id(),
            new
            {
                title = $"Çakışma Kart {token}",
                contactName = "Sahibin Değişikliği",
                version = openedByOwner.Version(),
            }
        );
        first.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var second = await client.UpdateCustomerAsync(
            sales,
            created.Id(),
            new
            {
                title = $"Çakışma Kart Satış {token}",
                contactName = "Satışın Değişikliği",
                tags = new[] { "satış" },
                version = openedBySales.Version(),
            }
        );

        var problem = await second.ShouldBeProblemAsync(
            HttpStatusCode.Conflict,
            "customer.concurrency_conflict"
        );
        problem
            .GetProperty("title")
            .GetString()
            .ShouldBe("Bu kart siz düzenlerken başka biri tarafından değiştirildi.");
        var stored = await client.GetCustomerOkAsync(sales, created.Id());
        stored.GetProperty("title").GetString().ShouldBe($"Çakışma Kart {token}");
        stored.OptionalString("contactName").ShouldBe("Sahibin Değişikliği");
        stored.Tags().ShouldBeEmpty();
        stored.Version().ShouldBe((await first.ReadElementAsync()).Version());
    }

    /// <summary>
    /// AC-5'in ikinci katmanı (VERIFY round 1 F-1): sürüm ön kontrolünü atlayan bir kayıt, eski sürümle
    /// veritabanının iyimser kilidine (<c>xmin</c>) takılır ve aradaki değişiklik korunur.
    /// </summary>
    [Fact]
    public async Task UpdateCustomer_StaleVersionPastPreCheck_RejectedByRowVersion()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var title = $"Kilit Kart {token}";
        var created = await client.CreateCustomerOkAsync(
            owner,
            new { title, phone = "0212 555 00 01" }
        );
        using (
            var bumped = await client.UpdateCustomerAsync(
                owner,
                created.Id(),
                new
                {
                    title,
                    phone = "0212 555 00 02",
                    version = created.Version(),
                }
            )
        )
        {
            bumped.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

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
        var customer = (await repository.GetForUpdateAsync(created.Id(), CancellationToken.None))!;
        customer.Update(title, null, null, "0212 555 00 03", null, factory.Clock.GetUtcNow());

        await Should.ThrowAsync<CustomerConcurrencyConflictException>(() =>
            repository.UpdateAsync(customer, (uint)created.Version(), CancellationToken.None)
        );

        var current = await client.GetCustomerOkAsync(owner, created.Id());
        current.GetProperty("phone").GetString().ShouldBe("0212 555 00 02");
    }

    private sealed record FixedTenantContext(Guid? OrganizationId, Guid? UserId) : ITenantContext;
}
