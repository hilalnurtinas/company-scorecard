using System.Net;
using System.Text.Json;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0011 — AC-13: Finans ve Görüntüleyici kazanma ve önizleme yapamaz (403, hiçbir şey yazılmaz) ama
/// İş bölümünü görür; başka kurumun teklifinde kazanma, önizleme ve iş "bulunamadı"dır (varlık
/// sızdırılmaz, hiçbir şey yazılmaz); oturumsuz ya da süresi dolmuş oturum 401.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuoteWinAccessTests(ApiFactory factory)
{
    [Theory]
    [InlineData("finance")]
    [InlineData("viewer")]
    public async Task WinQuote_FinanceAndViewer_Forbidden(string role)
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Rol Kazan {token}");
        var today = factory.Today();
        var sent = await client.SentAsync(owner, customerId, $"Rol Kazan {token}", today, today);
        var revised = await client.RevisedAsync(
            owner,
            customerId,
            $"Rol Kazan R {token}",
            today,
            today
        );
        var user = role == "finance" ? factory.TenantAFinance : factory.TenantAViewer;
        var session = await client.TokenForAsync(factory, user);
        var before = await factory.TenantStateAsync(factory.TenantA);

        foreach (var quote in new[] { sent, revised })
        {
            using var response = await client.WinQuoteAsync(
                session,
                quote.Id(),
                QuoteWinRequests.WinBody(today, quote.Version(), QuoteWinRequests.Equal, 3)
            );
            await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
            await factory.ShouldBeUnchangedAsync(client, owner, factory.TenantA, quote, before);
        }

        // Bu roller kazanılmış teklifin işini görür.
        await client.WinOkAsync(owner, sent, today);
        (await client.JobOkAsync(session, sent.Id())).Text("status").ShouldBe("active");
        (await client.GetQuoteOkAsync(session, sent.Id())).Has("jobNumber").ShouldBeTrue();
    }

    [Theory]
    [InlineData("finance")]
    [InlineData("viewer")]
    public async Task WinPreview_FinanceAndViewer_Forbidden(string role)
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Rol Önizleme {token}");
        var today = factory.Today();
        var sent = await client.SentAsync(owner, customerId, $"Rol Ö {token}", today, today);
        var user = role == "finance" ? factory.TenantAFinance : factory.TenantAViewer;
        var session = await client.TokenForAsync(factory, user);

        using var response = await client.PreviewWinAsync(
            session,
            sent.Id(),
            today,
            QuoteWinRequests.Equal,
            3,
            today.Month()
        );
        await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");

        // Satış ve Sahip önizler.
        foreach (var writer in new[] { factory.TenantA, factory.TenantASales })
        {
            var writerSession = await client.TokenForAsync(factory, writer);
            (
                await client.PreviewOkAsync(
                    writerSession,
                    sent.Id(),
                    today,
                    QuoteWinRequests.Equal,
                    3,
                    today.Month()
                )
            )
                .Text("total")
                .ShouldBe("1000.00");
        }
    }

    [Fact]
    public async Task WinQuote_OtherTenant_NotFound()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenantB = await client.TokenForAsync(factory, factory.TenantB);
        var bCustomer = await client.CreateCustomerIdAsync(tenantB, $"Gizli B Kazan {token}");
        var today = factory.Today();
        var bSent = await client.SentAsync(tenantB, bCustomer, $"Gizli B {token}", today, today);
        var bWon = await client.WinOkAsync(
            tenantB,
            await client.SentAsync(tenantB, bCustomer, $"Gizli B K {token}", today, today),
            today
        );
        var bBefore = await factory.TenantStateAsync(factory.TenantB);
        var aBefore = await factory.TenantStateAsync(factory.TenantA);
        var tenantA = await client.TokenForAsync(factory, factory.TenantA);
        var randomId = Guid.CreateVersion7();
        var notFound = await (await client.GetJobAsync(tenantA, randomId)).NotFoundBodyAsync();

        foreach (var quote in new[] { bSent, bWon })
        {
            foreach (var id in new[] { quote.Id(), randomId })
            {
                var body = QuoteWinRequests.WinBody(today, quote.Version());
                (
                    await (await client.WinQuoteAsync(tenantA, id, body)).NotFoundBodyAsync()
                ).ShouldBe(notFound);
                (
                    await (
                        await client.PreviewWinAsync(
                            tenantA,
                            id,
                            today,
                            QuoteWinRequests.OneTime,
                            null,
                            today.Month()
                        )
                    ).NotFoundBodyAsync()
                ).ShouldBe(notFound);
                (await (await client.GetJobAsync(tenantA, id)).NotFoundBodyAsync()).ShouldBe(
                    notFound
                );
            }
        }

        // B'nin verisi değişmedi; A'da hiçbir şey yazılmadı.
        await factory.ShouldBeUnchangedAsync(client, tenantB, factory.TenantB, bSent, bBefore);
        (await client.GetQuoteOkAsync(tenantB, bWon.Id())).GetRawText().ShouldBe(bWon.GetRawText());
        (await factory.TenantStateAsync(factory.TenantA)).ShouldBe(aBefore);
        (await client.ListByStatusOkAsync(tenantA, "won", search: token)).Total().ShouldBe(0);
    }

    [Fact]
    public async Task WinQuote_Anonymous_Unauthorized()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Oturumsuz Kazan {token}");
        var today = factory.Today();
        var sent = await client.SentAsync(owner, customerId, $"Oturumsuz K {token}", today, today);
        var won = await client.WinOkAsync(
            owner,
            await client.SentAsync(owner, customerId, $"Oturumsuz W {token}", today, today),
            today
        );
        var before = await factory.TenantStateAsync(factory.TenantA);

        foreach (var session in new string?[] { null, "gecersiz.token.degeri" })
        {
            await ShouldBeUnauthenticatedAsync(client, session, sent, won, today);
        }

        factory.Clock.Advance(TimeSpan.FromMinutes(15));
        await ShouldBeUnauthenticatedAsync(client, owner, sent, won, today);

        var fresh = await client.TokenForAsync(factory, factory.TenantA);
        await factory.ShouldBeUnchangedAsync(client, fresh, factory.TenantA, sent, before);
    }

    private static async Task ShouldBeUnauthenticatedAsync(
        HttpClient client,
        string? session,
        JsonElement sent,
        JsonElement won,
        DateOnly today
    )
    {
        var requests = new Func<Task<HttpResponseMessage>>[]
        {
            () =>
                client.WinQuoteAsync(
                    session,
                    sent.Id(),
                    QuoteWinRequests.WinBody(today, sent.Version())
                ),
            () =>
                client.PreviewWinAsync(
                    session,
                    sent.Id(),
                    today,
                    QuoteWinRequests.OneTime,
                    null,
                    today.Month()
                ),
            () => client.GetJobAsync(session, won.Id()),
        };
        foreach (var request in requests)
        {
            using var response = await request();
            await response.ShouldBeProblemAsync(
                HttpStatusCode.Unauthorized,
                "auth.unauthenticated"
            );
        }
    }
}
