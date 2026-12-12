using System.Diagnostics;
using System.Net;
using System.Reflection;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.TestSupport.Import;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Expenses;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyScorecard.WebAPI.IntegrationTests.Imports;

/// <summary>
/// Spec 0023 — AC-8 (Satış ve Görüntüleyici 403, oturumsuz 401, güncel rolü değişen aktaran 403; başka kurumun
/// kategorisi eşleşmez; açıklama ve dosya adı loglanmaz), AC-9 (10.000 satır), AC-3 (yazmadan sonra düşen kayıt her
/// şeyi geri alır).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ExpenseImportAccessTests(ApiFactory factory)
{
    private static byte[] File(params IReadOnlyList<object?>[] rows) =>
        XlsxBuilder.Build([ExpenseImportTests.Headers, .. rows]);

    private async Task<int> CountAsync(TestTenant tenant) =>
        await factory.ExpenseCountAsync(tenant);

    [Fact]
    public async Task SalesViewerAnonymousAndDemotedFinance_Rejected()
    {
        using var client = factory.CreateClient();
        var (owner, _) = await client.ExpenseTenantAsync(factory, "Gider Aktarım Yetki");
        var file = File(["01.12.2026", "Personel", "1.000"]);
        foreach (var role in new[] { UserRole.Sales, UserRole.Viewer })
        {
            var user = await factory.AddUserAsync(owner, $"Gider Aktarım {role}", role);
            var token = await client.TokenForAsync(factory, user);
            foreach (var url in new[] { "/api/expense-imports/preview", "/api/expense-imports" })
            {
                using var response = await client.PostExpenseFileAsync(url, token, file);
                await Customers.CustomerRequests.ShouldBeProblemAsync(
                    response,
                    HttpStatusCode.Forbidden,
                    "auth.forbidden"
                );
            }
        }

        using (
            var anonymous = await client.PostExpenseFileAsync("/api/expense-imports", null, file)
        )
        {
            anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        // Finans'tan Satış'a çekilmiş, eski token'lı kullanıcı (0022 review 1 L-1 dersi).
        var finance = await factory.AddUserAsync(owner, "Gider Aktarım Finans", UserRole.Finance);
        var financeToken = await client.TokenForAsync(factory, finance);
        await factory.WithTenantDbAsync(owner, async db =>
            await db
                .Users.Where(u => u.Id == finance.UserId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, UserRole.Sales))
        );
        using (
            var demoted = await client.PostExpenseFileAsync(
                "/api/expense-imports",
                financeToken,
                file
            )
        )
        {
            await Customers.CustomerRequests.ShouldBeProblemAsync(
                demoted,
                HttpStatusCode.Forbidden,
                "auth.forbidden"
            );
        }

        (await CountAsync(owner)).ShouldBe(0);
    }

    [Fact]
    public async Task OtherTenantCategory_NotMatched_DescriptionNotLogged()
    {
        using var client = factory.CreateClient();
        var marker = Customers.CustomerRequests.NewToken();
        var (owner, ownerToken) = await client.ExpenseTenantAsync(
            factory,
            $"Gider Aktarım KVKK {marker}"
        );
        var (_, otherToken) = await client.ExpenseTenantAsync(
            factory,
            $"Gider Aktarım Diğer {marker}"
        );
        using (var created = await client.CreateCategoryAsync(otherToken, $"Başkasının {marker}"))
        {
            created.IsSuccessStatusCode.ShouldBeTrue();
        }

        var preview = await client.ExpensePreviewOkAsync(
            ownerToken,
            File(["01.12.2026", $"Başkasının {marker}", "1.000", $"Gizli açıklama {marker}"])
        );
        preview
            .Errors()
            .ShouldBe(["B2: Bu adla gider kategorisi yok. Önce Giderler ekranında açın."]);

        using var response = await client.PostExpenseFileAsync(
            "/api/expense-imports",
            ownerToken,
            File(["01.12.2026", "Personel", "1.000", $"Gizli açıklama {marker}"]),
            $"gizli-{marker}.xlsx"
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await CountAsync(owner)).ShouldBe(1);
        factory.CapturedLogs.ShouldAllBe(line =>
            !line.Contains($"Gizli açıklama {marker}") && !line.Contains($"gizli-{marker}")
        );
    }

    [Fact]
    public async Task TenThousandRows_Under15s()
    {
        using var client = factory.CreateClient();
        var (tenant, token) = await client.ExpenseTenantAsync(factory, "Gider Aktarım Hacim");
        var file = File([
            .. Enumerable
                .Range(1, 10_000)
                .Select(i =>
                    (IReadOnlyList<object?>)
                        [
                            new DateTime(2026, 1 + (i % 12), 1 + (i % 28)).ToString("dd.MM.yyyy"),
                            "Personel",
                            100.0 + i,
                            $"Hacim gideri {i:D5}",
                        ]
                ),
        ]);

        var preview = Stopwatch.StartNew();
        var result = await client.ExpensePreviewOkAsync(token, file);
        preview.Stop();
        result.GetProperty("expenseCount").GetInt32().ShouldBe(10_000);
        preview.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(15));

        var import = Stopwatch.StartNew();
        using var response = await client.PostExpenseFileAsync("/api/expense-imports", token, file);
        import.Stop();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        import.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(15));
        (await CountAsync(tenant)).ShouldBe(10_000);
    }

    [Fact]
    public async Task FailureAfterWrite_RollsBackEverything()
    {
        using var failing = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                var descriptor = services.Single(d => d.ServiceType == typeof(IExpenseRepository));
                var inner = descriptor.ImplementationType!;
                services.Remove(descriptor);
                services.AddScoped(inner);
                services.AddScoped(sp =>
                    FailingAfterSave.Wrap((IExpenseRepository)sp.GetRequiredService(inner))
                );
            })
        );
        using var client = failing.CreateClient();
        var (tenant, token) = await client.ExpenseTenantAsync(factory, "Gider Aktarım Geri Alma");

        using var response = await client.PostExpenseFileAsync(
            "/api/expense-imports",
            token,
            File(["01.12.2026", "Personel", "1.000"], ["10.11.2026", "Pazarlama", "500"])
        );

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        (await CountAsync(tenant)).ShouldBe(0);
        var events = 0;
        await factory.WithTenantDbAsync(tenant, async db =>
            events = await db.EventLog.CountAsync(e =>
                e.EntityType == "expense" || e.EntityType == "expense_import"
            )
        );
        events.ShouldBe(0);
    }

    /// <summary>Depoyu sarar: <c>SaveAsync</c> gerçekten yazar, sonra düşer (zincir transaction'ı geri almalı).</summary>
    public class FailingAfterSave : DispatchProxy
    {
        private IExpenseRepository inner = null!;

        public static IExpenseRepository Wrap(IExpenseRepository inner)
        {
            var proxy = Create<IExpenseRepository, FailingAfterSave>();
            ((FailingAfterSave)(object)proxy).inner = inner;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            var result = targetMethod!.Invoke(inner, args);
            if (targetMethod.Name != nameof(IExpenseRepository.SaveAsync))
            {
                return result;
            }

            return ((Task)result!).ContinueWith(
                _ => throw new InvalidOperationException("Test: yazmadan sonra düştü."),
                TaskScheduler.Default
            );
        }
    }
}
