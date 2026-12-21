using System.Buffers.Text;
using System.Net;
using System.Text.Json.Nodes;
using CompanyScorecard.Application.Common.Notifications;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using Microsoft.Extensions.DependencyInjection;
using static CompanyScorecard.WebAPI.IntegrationTests.Notifications.WeeklySummaryRequests;

namespace CompanyScorecard.WebAPI.IntegrationTests.Notifications;

/// <summary>
/// Spec 0038 — AC-11 (Req 11, 13; plan R7): bağlantıyı açmak (önizleme) tercihi değiştirmez; "Özeti kapat" kapatır ve
/// sonraki pazartesi o kişiye özet gitmez; iki kez kapatma hata vermez; değiştirilmiş, başka kullanıcıya/kuruma ait ya
/// da 30 günden eski bağlantı "bulunamadı" alır ve hiçbir şey değişmez; sayfada adres maskelidir.
/// </summary>
[Collection(WeeklySummaryCollection.Name)]
[Trait("Category", "Integration")]
public sealed class WeeklySummaryUnsubscribeTests(WeeklySummaryFixture fixture)
{
    private ApiFactory Factory => fixture.Factory;

    [Fact]
    public async Task Unsubscribe_Preview_DoesNotChange()
    {
        using var client = Factory.CreateClient();
        var (owner, token) = await MailedAsync(client, "Önizleme");
        var link = Factory.Mail.SingleTo(owner.Email).UnsubscribeToken();

        for (var i = 0; i < 2; i++)
        {
            using var response = await client.PreviewUnsubscribeAsync(link);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            var body = await response.ReadElementAsync();
            body.GetProperty("organizationName").GetString().ShouldBe(owner.OrganizationName);
            body.GetProperty("maskedEmail")
                .GetString()
                .ShouldBe($"{owner.Email[0]}***@x-test.example");
            body.ToString().ShouldNotContain(owner.Email);
        }

        (await Factory.PreferencesAsync(owner)).ShouldBeEmpty();
        (await client.PreferenceOkAsync(token)).Enabled.ShouldBeTrue();
        await Factory.RunAsync(LocalIstanbul(2026, 12, 28));
        Factory.Mail.To(owner.Email).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Unsubscribe_Confirm_Idempotent()
    {
        using var client = Factory.CreateClient();
        var (owner, token) = await MailedAsync(client, "Kapatma");
        var link = Factory.Mail.SingleTo(owner.Email).UnsubscribeToken();

        using (var first = await client.UnsubscribeAsync(link))
        {
            first.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        using (var second = await client.UnsubscribeAsync(link))
        {
            second.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        (await client.PreferenceOkAsync(token)).Enabled.ShouldBeFalse();
        (await Factory.PreferencesAsync(owner)).Single().Enabled.ShouldBeFalse();

        // Sonraki pazartesi o kişiye özet gitmez.
        await Factory.RunAsync(LocalIstanbul(2026, 12, 28));
        Factory.Mail.To(owner.Email).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Unsubscribe_TamperedOtherUserExpired_NotFound()
    {
        using var client = Factory.CreateClient();
        var (owner, token) = await MailedAsync(client, "Geçersiz Bağlantı");
        var other = await Factory.AddTenantAsync(
            $"Başka Kurum {CustomerRequests.NewToken()}",
            Domain.Users.UserRole.Owner
        );
        var link = Factory.Mail.SingleTo(owner.Email).UnsubscribeToken();
        var tokens = Factory.Services.GetRequiredService<IUnsubscribeTokens>();
        var now = Factory.Clock.GetUtcNow();
        var middle = link.Length / 2;
        var tampered = link[..middle] + (link[middle] == 'A' ? 'B' : 'A') + link[(middle + 1)..];
        string[] invalid =
        [
            tampered,
            // VERIFY 0038 F-1: içerik (sürüm, kurum, kullanıcı, verilme zamanı) geçerli ve süresi dolmamış, yalnız imza
            // baytları bozuk — tek başına HMAC doğrulaması reddeder.
            WithSignatureByteFlipped(link, 0),
            WithSignatureByteFlipped(link, ^1),
            link + "A",
            link[..^1],
            // Başka kurumun kimliği bu kullanıcıyla: kullanıcı o kurumda yok.
            tokens.Create(other.OrganizationId, owner.UserId, now),
            // Bu kurumun kimliği başka kurumun kullanıcısıyla.
            tokens.Create(owner.OrganizationId, other.UserId, now),
            // 30 gün dolmuş.
            tokens.Create(owner.OrganizationId, owner.UserId, now.AddDays(-30)),
            tokens.Create(owner.OrganizationId, owner.UserId, now.AddDays(-45)),
            "",
            "bozuk",
        ];

        // Review 0038 I-2: "aynı 404" gövdede de — hangi sebeple geçersiz olduğu (değiştirilmiş, başka kullanıcı, süresi
        // dolmuş) yanıttan anlaşılmaz. İsteğe özgü izleme kimliği (traceId) dışında gövde birebir aynıdır.
        var bodies = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in invalid)
        {
            using var preview = await client.PreviewUnsubscribeAsync(value);
            using var confirm = await client.UnsubscribeAsync(value);
            preview.StatusCode.ShouldBe(HttpStatusCode.NotFound, value);
            confirm.StatusCode.ShouldBe(HttpStatusCode.NotFound, value);
            bodies.Add(await WithoutTraceIdAsync(preview));
            bodies.Add(await WithoutTraceIdAsync(confirm));
        }

        bodies.Count.ShouldBe(1, string.Join(" | ", bodies));
        bodies.Single().ShouldNotBeNullOrWhiteSpace();

        (await Factory.PreferencesAsync(owner)).ShouldBeEmpty();
        (await Factory.PreferencesAsync(other)).ShouldBeEmpty();
        (await client.PreferenceOkAsync(token)).Enabled.ShouldBeTrue();

        // Sınırın içi: 29 günlük bağlantı hâlâ geçerli (önizleme).
        using var fresh = await client.PreviewUnsubscribeAsync(
            tokens.Create(owner.OrganizationId, owner.UserId, now.AddDays(-29))
        );
        fresh.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    /// <summary>Token'ın içeriğine dokunmadan 32 baytlık imzanın bir baytını değiştirir.</summary>
    private static string WithSignatureByteFlipped(string token, Index at)
    {
        const int payloadLength = 1 + 16 + 16 + 8;
        var bytes = Base64Url.DecodeFromChars(token);
        bytes.Length.ShouldBe(payloadLength + 32);
        bytes.AsSpan(payloadLength)[at] ^= 0x01;
        return Base64Url.EncodeToString(bytes);
    }

    private static async Task<string> WithoutTraceIdAsync(HttpResponseMessage response)
    {
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
        body.Remove("traceId");
        return body.ToJsonString();
    }

    /// <summary>Özet almış Sahip (21.12.2026 08:00) ve oturumu.</summary>
    private async Task<(TestTenant Owner, string Token)> MailedAsync(HttpClient client, string name)
    {
        var (owner, token, customer) = await client.SummaryTenantAsync(Factory, name);
        _ = await client.SentAsync(token, customer, "Açık", new(2026, 12, 1), new(2026, 12, 1));
        await Factory.RunAsync(WeeklySummaryFixture.Now);
        return (owner, token);
    }
}
