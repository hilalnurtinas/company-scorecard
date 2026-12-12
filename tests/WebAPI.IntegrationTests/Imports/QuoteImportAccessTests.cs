using System.Diagnostics;
using System.Net;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.TestSupport.Import;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Imports;

/// <summary>
/// Spec 0022 — AC-8: Finans ve Görüntüleyici 403, oturumsuz 401; başka kurumun müşterisi ve kullanıcısı eşleşmez ve
/// sızdırılmaz; konu, not, sorumlu e-postası ve dosya adı log, olay ve hata iletisinde geçmez. AC-9: 10.000 satır.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuoteImportAccessTests(ApiFactory factory)
{
    private static byte[] File(params IReadOnlyList<object?>[] rows) =>
        XlsxBuilder.Build([QuoteImportTests.Headers, .. rows]);

    [Fact]
    public async Task FinanceViewerAnonymous_Rejected_NothingWritten()
    {
        using var client = factory.CreateClient();
        var owner = await factory.AddTenantAsync(
            $"Teklif Aktarım Yetki {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        var ownerToken = await client.TokenForAsync(factory, owner);
        _ = await client.CreateCustomerOkAsync(ownerToken, new { title = "Yetki Müşteri" });
        var file = File(["Yetki Müşteri", "Konu", "1.000", "01.12.2026"]);
        foreach (var role in new[] { UserRole.Finance, UserRole.Viewer })
        {
            var user = await factory.AddUserAsync(owner, $"Teklif Aktarım {role}", role);
            var token = await client.TokenForAsync(factory, user);
            foreach (var url in new[] { "/api/quote-imports/preview", "/api/quote-imports" })
            {
                using var response = await client.PostQuoteFileAsync(url, token, file);
                await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
            }

            using var template = await client.SendAsync(
                HttpMethod.Get,
                "/api/quote-imports/template",
                token
            );
            await template.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
        }

        using (var anonymous = await client.PostQuoteFileAsync("/api/quote-imports", null, file))
        {
            anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        var count = 0;
        await factory.WithTenantDbAsync(owner, async db => count = await db.Quotes.CountAsync());
        count.ShouldBe(0);
    }

    [Fact]
    public async Task OtherTenantCustomerAndUser_NotMatched_PersonalDataNotLogged()
    {
        using var client = factory.CreateClient();
        var marker = CustomerRequests.NewToken();
        var owner = await factory.AddTenantAsync($"Teklif Aktarım KVKK {marker}", UserRole.Owner);
        var ownerToken = await client.TokenForAsync(factory, owner);
        _ = await client.CreateCustomerOkAsync(ownerToken, new { title = $"Kendi {marker}" });
        var other = await factory.AddTenantAsync($"Teklif Aktarım Diğer {marker}", UserRole.Owner);
        var otherToken = await client.TokenForAsync(factory, other);
        _ = await client.CreateCustomerOkAsync(otherToken, new { title = $"Başkasının {marker}" });

        var preview = await client.QuotePreviewOkAsync(
            ownerToken,
            File(
                [$"Başkasının {marker}", $"Gizli konu {marker}", "1.000", "01.12.2026"],
                [
                    $"Kendi {marker}",
                    $"Gizli konu {marker}",
                    "1.000",
                    "01.12.2026",
                    null,
                    null,
                    other.Email,
                ]
            )
        );
        preview
            .Errors()
            .ShouldBe([
                "A2: Bu unvanla müşteri yok. Önce müşteriyi açın ya da aktarın.",
                "G3: Bu e-postayla Sahip ya da Satış rolünde kullanıcı yok.",
            ]);
        preview.Errors().ShouldAllBe(e => !e.Contains(marker));

        using var response = await client.PostQuoteFileAsync(
            "/api/quote-imports",
            ownerToken,
            File([
                $"Kendi {marker}",
                $"Gizli konu {marker}",
                "1.000",
                "01.12.2026",
                null,
                null,
                owner.Email,
                $"Gizli not {marker}",
            ]),
            $"gizli-{marker}.xlsx"
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        factory.CapturedLogs.ShouldAllBe(line =>
            !line.Contains($"Gizli konu {marker}")
            && !line.Contains($"Gizli not {marker}")
            && !line.Contains($"gizli-{marker}")
            && !line.Contains(owner.Email)
            && !line.Contains(other.Email)
        );
    }

    [Fact]
    public async Task TenThousandRows_Under15s()
    {
        using var client = factory.CreateClient();
        var tenant = await factory.AddTenantAsync(
            $"Teklif Aktarım Hacim {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        var token = await client.TokenForAsync(factory, tenant);
        _ = await client.CreateCustomerOkAsync(token, new { title = "Hacim Müşterisi" });
        var file = File([
            .. Enumerable
                .Range(1, 10_000)
                .Select(i =>
                    (IReadOnlyList<object?>)
                        [
                            "Hacim Müşterisi",
                            $"Hacim teklifi {i:D5}",
                            1000.0 + i,
                            "01.12.2026",
                            "02.12.2026",
                        ]
                ),
        ]);

        var preview = Stopwatch.StartNew();
        var result = await client.QuotePreviewOkAsync(token, file);
        preview.Stop();
        result.GetProperty("quoteCount").GetInt32().ShouldBe(10_000);
        preview.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(15));

        var import = Stopwatch.StartNew();
        using var response = await client.PostQuoteFileAsync("/api/quote-imports", token, file);
        import.Stop();
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        import.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(15));
        var count = 0;
        await factory.WithTenantDbAsync(tenant, async db => count = await db.Quotes.CountAsync());
        count.ShouldBe(10_000);
    }
}
