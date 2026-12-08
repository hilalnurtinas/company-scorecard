using System.Net;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0006 — AC-5 (TASLAK düzenleme; numara ve R0 değişmez), AC-6 (iyimser kilit), AC-3 (eski Satış
/// sorumlusu korunarak düzenleme).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuoteUpdateTests(ApiFactory factory)
{
    [Fact]
    public async Task UpdateQuote_AllFields_Saved()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var firstCustomer = await client.CreateCustomerIdAsync(owner, $"Eski Müşteri {token}");
        var today = factory.Today();
        var created = await client.CreateQuoteOkAsync(
            owner,
            QuoteRequests
                .RequiredBody(firstCustomer, $"Eski konu {token}", "100,00")
                .With("validUntil", today.AddDays(5).Iso())
                .With("note", "Eski not")
        );

        foreach (
            var (user, assignee, round) in new[]
            {
                (factory.TenantA, factory.TenantASales, 1),
                (factory.TenantASales, factory.TenantA, 2),
            }
        )
        {
            var session = await client.TokenForAsync(factory, user);
            var current = await client.GetQuoteOkAsync(session, created.Id());
            var customerId = await client.CreateCustomerIdAsync(
                session,
                $"Yeni Müşteri {round} {token}"
            );
            var updated = await client.UpdateQuoteOkAsync(
                session,
                created.Id(),
                new Dictionary<string, object?>
                {
                    ["customerId"] = customerId,
                    ["subject"] = $"  Yeni   konu {round} {token} ",
                    ["amount"] = $"{round}.234.567,8{round}",
                    ["quoteDate"] = today.AddDays(-round).Iso(),
                    ["validUntil"] = today.AddDays(round * 10).Iso(),
                    ["assigneeId"] = assignee.UserId,
                    ["note"] = $" Yeni not {round} ",
                    ["version"] = current.Version(),
                }
            );

            var stored = await client.GetQuoteOkAsync(session, created.Id());
            foreach (var quote in new[] { updated, stored })
            {
                quote.Id().ShouldBe(created.Id());
                quote.GetProperty("customerId").GetGuid().ShouldBe(customerId);
                quote.Text("customerTitle").ShouldBe($"Yeni Müşteri {round} {token}");
                quote.Text("subject").ShouldBe($"Yeni konu {round} {token}");
                quote.Text("amount").ShouldBe($"{round}234567.8{round}");
                quote.Text("quoteDate").ShouldBe(today.AddDays(-round).Iso());
                quote.Text("validUntil").ShouldBe(today.AddDays(round * 10).Iso());
                quote.GetProperty("assigneeId").GetGuid().ShouldBe(assignee.UserId);
                quote.Text("assigneeName").ShouldBe(assignee.UserName);
                quote.Text("note").ShouldBe($"Yeni not {round}");
                quote.Text("status").ShouldBe("draft");
            }

            updated.Version().ShouldNotBe(current.Version());
            stored.Version().ShouldBe(updated.Version());
        }

        // İsteğe bağlı alanları boşaltmak "girilmemiş" yapar.
        var latest = await client.GetQuoteOkAsync(owner, created.Id());
        var cleared = await client.UpdateQuoteOkAsync(
            owner,
            created.Id(),
            QuoteRequests.UpdateBodyFrom(latest).With("validUntil", null).With("note", "   ")
        );
        cleared.OptionalString("validUntil").ShouldBeNull();
        cleared.OptionalString("note").ShouldBeNull();
        var after = await client.GetQuoteOkAsync(owner, created.Id());
        after.OptionalString("validUntil").ShouldBeNull();
        after.OptionalString("note").ShouldBeNull();
        (await client.ListQuotesOkAsync(owner, search: token)).Total().ShouldBe(1);
    }

    [Fact]
    public async Task UpdateQuote_NumberAndRevisionUnchanged()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var sales = await client.TokenForAsync(factory, factory.TenantASales);
        var customerId = await client.CreateCustomerIdAsync(sales, $"Numara Müşteri {token}");
        var created = await client.CreateQuoteOkAsync(
            sales,
            QuoteRequests.RequiredBody(customerId, $"Numara {token}", "10")
        );

        var current = created;
        for (var i = 1; i <= 3; i++)
        {
            current = await client.UpdateQuoteOkAsync(
                sales,
                created.Id(),
                QuoteRequests
                    .UpdateBodyFrom(current)
                    .With("subject", $"Numara {i} {token}")
                    .With("amount", $"{i}0,{i}")
            );
            current.Number().ShouldBe(created.Number());
            current.Text("revision").ShouldBe("R0");
        }

        // Düzenleme sayacı ilerletmez: sonraki teklif bir sonraki numarayı alır.
        var next = await client.CreateQuoteOkAsync(
            sales,
            QuoteRequests.RequiredBody(customerId, $"Sonraki {token}")
        );
        Sequence(next.Number()).ShouldBe(Sequence(created.Number()) + 1);

        // R0 yerinde düzenlenir: teklifin tek sürüm satırı vardır.
        await factory.WithTenantDbAsync(factory.TenantASales, async db =>
        {
            var revisions = await db
                .QuoteRevisions.AsNoTracking()
                .Where(r => r.QuoteId == created.Id())
                .ToListAsync();
            revisions.Count.ShouldBe(1);
            revisions[0].RevisionNo.ShouldBe(0);
            revisions[0].Amount.ShouldBe(30.3m);
        });
    }

    [Fact]
    public async Task UpdateQuote_StaleVersion_ConflictAndFirstKept()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var sales = await client.TokenForAsync(factory, factory.TenantASales);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Çakışma Müşteri {token}");
        var created = await client.CreateQuoteOkAsync(
            owner,
            QuoteRequests.RequiredBody(customerId, $"Çakışma {token}", "500,00")
        );

        var openedByOwner = await client.GetQuoteOkAsync(owner, created.Id());
        var openedBySales = await client.GetQuoteOkAsync(sales, created.Id());
        openedBySales.Version().ShouldBe(openedByOwner.Version());

        // Birincinin değişikliği yalnız R0'daki tutardır (saat donuk): teklifin sürümü yine de ilerler.
        var first = await client.UpdateQuoteOkAsync(
            owner,
            created.Id(),
            QuoteRequests.UpdateBodyFrom(openedByOwner).With("amount", "750,00")
        );
        first.Version().ShouldNotBe(openedByOwner.Version());

        using var second = await client.UpdateQuoteAsync(
            sales,
            created.Id(),
            QuoteRequests
                .UpdateBodyFrom(openedBySales)
                .With("subject", $"Satışın konusu {token}")
                .With("note", "Satışın notu")
        );

        var problem = await second.ShouldBeProblemAsync(
            HttpStatusCode.Conflict,
            "quote.concurrency_conflict"
        );
        problem
            .Text("title")
            .ShouldBe("Bu teklif siz düzenlerken başka biri tarafından değiştirildi.");
        var stored = await client.GetQuoteOkAsync(sales, created.Id());
        stored.Text("amount").ShouldBe("750.00");
        stored.Text("subject").ShouldBe($"Çakışma {token}");
        stored.OptionalString("note").ShouldBeNull();
        stored.Version().ShouldBe(first.Version());
    }

    [Fact]
    public async Task UpdateQuote_FormerSalesOwnerUnchanged_Saved()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var formerSales = await factory.AddUserAsync(
            factory.TenantA,
            $"Eski Satışçı {token}",
            UserRole.Sales
        );
        var customerId = await client.CreateCustomerIdAsync(owner, $"Devir Müşteri {token}");
        var created = await client.CreateQuoteOkAsync(
            owner,
            QuoteRequests
                .RequiredBody(customerId, $"Devir {token}")
                .With("assigneeId", formerSales.UserId)
        );

        // Kullanıcının rolü artık Satış değil (rol yönetimi henüz yok: doğrudan veritabanında).
        await factory.WithTenantDbAsync(factory.TenantA, db =>
            db.Users.Where(u => u.Id == formerSales.UserId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, UserRole.Finance))
        );

        // Sorumlu değiştirilmeden diğer alanlar düzenlenir.
        var updated = await client.UpdateQuoteOkAsync(
            owner,
            created.Id(),
            QuoteRequests.UpdateBodyFrom(created).With("subject", $"Devir düzenlendi {token}")
        );
        updated.GetProperty("assigneeId").GetGuid().ShouldBe(formerSales.UserId);
        updated.Text("subject").ShouldBe($"Devir düzenlendi {token}");

        // Ama bu kullanıcı yeniden atanamaz: önce başkasına, sonra geri.
        var reassigned = await client.UpdateQuoteOkAsync(
            owner,
            created.Id(),
            QuoteRequests.UpdateBodyFrom(updated).With("assigneeId", factory.TenantA.UserId)
        );
        using var back = await client.UpdateQuoteAsync(
            owner,
            created.Id(),
            QuoteRequests.UpdateBodyFrom(reassigned).With("assigneeId", formerSales.UserId)
        );
        var problem = await back.ShouldBeProblemAsync(
            HttpStatusCode.BadRequest,
            "request.validation_failed"
        );
        problem
            .GetProperty("errors")
            .EnumerateObject()
            .Select(e => e.Name)
            .ShouldBe(["assigneeId"]);
        (await client.GetQuoteOkAsync(owner, created.Id()))
            .GetProperty("assigneeId")
            .GetGuid()
            .ShouldBe(factory.TenantA.UserId);

        // Yeni teklifte de sorumlu olamaz; sorumlu listesinde de yok.
        using var rejected = await client.CreateQuoteAsync(
            owner,
            QuoteRequests
                .RequiredBody(customerId, $"Devir yeni {token}")
                .With("assigneeId", formerSales.UserId)
        );
        await rejected.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "request.validation_failed");
        using var assignees = await client.ListAssigneesAsync(owner);
        (await assignees.ReadElementAsync())
            .EnumerateArray()
            .Select(a => a.Id())
            .ShouldNotContain(formerSales.UserId);
    }

    private static int Sequence(string number) =>
        int.Parse(number.Split('-')[2], System.Globalization.CultureInfo.InvariantCulture);
}
