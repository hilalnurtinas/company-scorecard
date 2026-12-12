using System.Net;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Expenses;

/// <summary>
/// Spec 0019 — AC-12 (yetki ve izolasyon): dört rol okur; yalnız Sahip ve Finans değiştirir; başka kurumun gideri,
/// kategorisi ve kuralı görünmez ve değiştirilemez; oturumsuz istek 401.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ExpenseAccessTests(ApiFactory factory)
{
    private const string December = "2026-12";

    [Fact]
    public async Task ExpenseWrites_OwnerAndFinanceOnly_ReadAllRoles()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.ExpenseTenantAsync(factory, "Gider Yetki");
        var finance = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, "Finans Gider", UserRole.Finance)
        );
        var sales = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, "Satış Gider", UserRole.Sales)
        );
        var viewer = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, "Görüntüleyici Gider", UserRole.Viewer)
        );
        var c = await client.CategoryIdsAsync(owner);
        var byFinance = await client.CreateOkAsync(
            finance,
            "2026-12-01",
            c["Pazarlama"],
            "1.000",
            null,
            repeat: true
        );
        var ruleId = byFinance.GetProperty("recurrenceId").GetGuid();
        var month = await client.MonthOkAsync(owner, December);

        foreach (var reader in new[] { sales, viewer })
        {
            (await client.MonthOkAsync(reader, December)).GetRawText().ShouldBe(month.GetRawText());
            (await client.CategoriesOkAsync(reader)).GetArrayLength().ShouldBe(4);
            using (var rule = await client.RecurrenceAsync(reader, ruleId))
            {
                rule.StatusCode.ShouldBe(HttpStatusCode.OK);
            }

            var writes = new Func<Task<HttpResponseMessage>>[]
            {
                () =>
                    client.CreateAsync(
                        reader,
                        ExpenseRequests.Body("2026-12-02", c["Pazarlama"], "1")
                    ),
                () =>
                    client.UpdateAsync(
                        reader,
                        byFinance.Id(),
                        "2026-12-02",
                        c["Pazarlama"],
                        "2",
                        null,
                        byFinance.Ver()
                    ),
                () => client.DeleteAsync(reader, byFinance.Id(), byFinance.Ver()),
                () => client.ConfirmAsync(reader, ruleId, "2027-01"),
                () => client.SkipAsync(reader, ruleId, December),
                () =>
                    client.UpdateRecurrenceAsync(
                        reader,
                        ruleId,
                        c["Pazarlama"],
                        "2",
                        null,
                        null,
                        1
                    ),
                () => client.EndRecurrenceAsync(reader, ruleId, December, 1),
                () => client.CreateCategoryAsync(reader, "Yeni"),
                () => client.RenameCategoryAsync(reader, c["Pazarlama"], "Reklam"),
                () => client.DeleteCategoryAsync(reader, c["Personel"]),
            };
            foreach (var write in writes)
            {
                using var response = await write();
                await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
            }
        }

        (await client.MonthOkAsync(owner, December)).GetRawText().ShouldBe(month.GetRawText());
    }

    [Fact]
    public async Task OtherOrganization_CannotSeeOrChange()
    {
        using var client = factory.CreateClient();
        var (_, owner) = await client.ExpenseTenantAsync(factory, "Gider Kiracı A");
        var (_, other) = await client.ExpenseTenantAsync(factory, "Gider Kiracı B");
        var c = await client.CategoryIdsAsync(owner);
        var expense = await client.CreateOkAsync(
            owner,
            "2026-12-01",
            c["Pazarlama"],
            "1.000",
            null,
            repeat: true
        );
        var ruleId = expense.GetProperty("recurrenceId").GetGuid();
        var category = c["Pazarlama"];

        var otherMonth = await client.MonthOkAsync(other, December);
        otherMonth.Items("expenses").ShouldBeEmpty();
        otherMonth.Items("suggestions").ShouldBeEmpty();
        (await client.CategoryIdsAsync(other)).Values.ShouldNotContain(category);

        var attempts = new Func<Task<HttpResponseMessage>>[]
        {
            // Review round 1 M-1: onay, kural düzenleme ve bitirme, başka kurumun kategorisiyle değiştirme.
            () => client.ConfirmAsync(other, ruleId, "2027-01"),
            () => client.ConfirmAsync(other, ruleId, "2026-12"),
            () => client.UpdateRecurrenceAsync(other, ruleId, category, "2", null, null, 1),
            () => client.EndRecurrenceAsync(other, ruleId, "2026-12", 1),
            () =>
                client.UpdateAsync(
                    other,
                    expense.Id(),
                    "2026-12-02",
                    category,
                    "2",
                    null,
                    expense.Ver()
                ),
            () => client.DeleteAsync(other, expense.Id(), expense.Ver()),
            () => client.RecurrenceAsync(other, ruleId),
            () => client.SkipAsync(other, ruleId, "2027-01"),
            () => client.RenameCategoryAsync(other, category, "Reklam"),
            () => client.DeleteCategoryAsync(other, category),
        };
        foreach (var attempt in attempts)
        {
            using var response = await attempt();
            await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        }

        // Kendi kaydını başka kurumun kategorisiyle değiştirmek de 404 (kategori kiracı filtresi altında).
        var foreignCategory = (await client.CategoryIdsAsync(other))["Pazarlama"];
        using (
            var update = await client.UpdateAsync(
                owner,
                expense.Id(),
                "2026-12-02",
                foreignCategory,
                "2",
                null,
                expense.Ver()
            )
        )
        {
            await update.ShouldBeProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        }

        using (var rule = await client.RecurrenceAsync(owner, ruleId))
        {
            var version = (await rule.ReadElementAsync()).Ver();
            using var updateRule = await client.UpdateRecurrenceAsync(
                owner,
                ruleId,
                foreignCategory,
                "2",
                null,
                null,
                version
            );
            await updateRule.ShouldBeProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        }

        (await client.MonthOkAsync(owner, December))
            .Items("expenses")
            .Single()
            .Str("amountWhole")
            .ShouldBe("1000");
    }

    [Fact]
    public async Task Unauthenticated_Rejected()
    {
        using var client = factory.CreateClient();
        foreach (
            var response in new[]
            {
                await client.MonthAsync(null, December),
                await client.CategoriesAsync(null),
                await client.CreateAsync(
                    null,
                    ExpenseRequests.Body("2026-12-01", Guid.NewGuid(), "1")
                ),
                await client.ConfirmAsync(null, Guid.NewGuid(), December),
            }
        )
        {
            using (response)
            {
                response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            }
        }
    }
}
