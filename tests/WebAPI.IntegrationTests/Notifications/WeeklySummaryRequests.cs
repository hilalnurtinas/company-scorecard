using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using CompanyScorecard.Application.Common.Notifications;
using CompanyScorecard.Application.Features.Notifications.Content;
using CompanyScorecard.Application.Features.Notifications.RunWeeklySummaries;
using CompanyScorecard.Domain.Notifications;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NArchitecture.Core.Mediator;

namespace CompanyScorecard.WebAPI.IntegrationTests.Notifications;

/// <summary>Spec 0038 testlerinin yardımcıları: komutu çalıştırma, uçlar, ileti okuma ve gönderim kayıtları.</summary>
internal static partial class WeeklySummaryRequests
{
    public const string PreferencePath = "/api/me/weekly-summary";
    public const string PreviewPath = "/api/weekly-summary/unsubscribe/preview";
    public const string UnsubscribePath = "/api/weekly-summary/unsubscribe";

    private static readonly TimeSpan Istanbul = TimeSpan.FromHours(3);

    /// <summary>Kurum saatinde (İstanbul, UTC+3) verilen an.</summary>
    public static DateTimeOffset LocalIstanbul(
        int year,
        int month,
        int day,
        int hour = 8,
        int minute = 0
    ) => new(year, month, day, hour, minute, 0, Istanbul);

    /// <summary>
    /// Zamanlayıcının yaptığını yapar: <see cref="RunWeeklySummariesCommand"/>'ı HTTP isteği dışında, yeni bir kapsamda
    /// gönderir. Yanıt: gönderilen e-posta sayısı (bütün kurumlar).
    /// </summary>
    public static async Task<int> RunAsync(this ApiFactory factory, DateTimeOffset now)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope
            .ServiceProvider.GetRequiredService<ISender>()
            .Send(new RunWeeklySummariesCommand(now));
    }

    /// <summary>Kendi kurumunda Sahip (oturum) ve bir müşteri.</summary>
    public static async Task<(
        TestTenant Owner,
        string OwnerToken,
        Guid Customer
    )> SummaryTenantAsync(this HttpClient client, ApiFactory factory, string name)
    {
        var token = CustomerRequests.NewToken();
        var owner = await factory.AddTenantAsync($"{name} {token}", UserRole.Owner);
        var ownerToken = await client.TokenForAsync(factory, owner);
        var customer = await client.CreateCustomerIdAsync(ownerToken, $"Müşteri {name} {token}");
        return (owner, ownerToken, customer);
    }

    public static Task<HttpResponseMessage> GetPreferenceAsync(
        this HttpClient client,
        string? token
    ) => client.SendAsync(HttpMethod.Get, PreferencePath, token);

    public static Task<HttpResponseMessage> SetPreferenceAsync(
        this HttpClient client,
        string? token,
        object body
    ) => client.SendAsync(HttpMethod.Put, PreferencePath, token, body);

    public static async Task<(bool Enabled, string Email)> PreferenceOkAsync(
        this HttpClient client,
        string token
    )
    {
        using var response = await client.GetPreferenceAsync(token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return Read(await response.ReadElementAsync());
    }

    public static async Task<(bool Enabled, string Email)> SetPreferenceOkAsync(
        this HttpClient client,
        string token,
        bool enabled
    )
    {
        using var response = await client.SetPreferenceAsync(token, new { enabled });
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return Read(await response.ReadElementAsync());
    }

    public static Task<HttpResponseMessage> PreviewUnsubscribeAsync(
        this HttpClient client,
        string token
    ) => client.SendAsync(HttpMethod.Post, PreviewPath, null, new { token });

    public static Task<HttpResponseMessage> UnsubscribeAsync(
        this HttpClient client,
        string token
    ) => client.SendAsync(HttpMethod.Post, UnsubscribePath, null, new { token });

    /// <summary>İletideki kapatma bağlantısının token'ı (adresin fragment'ı).</summary>
    public static string UnsubscribeToken(this EmailMessage message)
    {
        var match = UnsubscribeLink().Match(message.TextBody);
        match.Success.ShouldBeTrue("iletide kapatma bağlantısı yok");
        message.HtmlBody.ShouldContain(
            $"{ApiFactory.AppBaseUrl}/ozet-kapat#{match.Groups[1].Value}"
        );
        return match.Groups[1].Value;
    }

    /// <summary>Bu adrese giden tek ileti.</summary>
    public static EmailMessage SingleTo(this FakeEmailSender mail, string email)
    {
        var messages = mail.To(email);
        messages.Count.ShouldBe(1, $"bu alıcıya giden ileti sayısı");
        return messages[0];
    }

    /// <summary>HTML'nin görünen metni: etiketler atılır, varlıklar çözülür, boşluk tekleşir.</summary>
    public static string VisibleText(this EmailMessage message) =>
        Spaces().Replace(WebUtility.HtmlDecode(Tags().Replace(message.HtmlBody, " ")), " ").Trim();

    /// <summary>Düz metnin satırları tek boşlukla.</summary>
    public static string PlainText(this EmailMessage message) =>
        Spaces().Replace(message.TextBody, " ").Trim();

    public static string Money(string invariantWhole) =>
        WeeklySummaryMessage.Money(
            decimal.Parse(invariantWhole, System.Globalization.CultureInfo.InvariantCulture)
        );

    /// <summary>Kurumun gönderim kayıtları (kiracı bağlamıyla).</summary>
    public static async Task<List<WeeklySummaryDispatch>> DispatchesAsync(
        this ApiFactory factory,
        TestTenant tenant
    )
    {
        List<WeeklySummaryDispatch> rows = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            rows = await db
                .WeeklySummaryDispatches.AsNoTracking()
                .OrderBy(d => d.WeekStart)
                .ThenBy(d => d.Id)
                .ToListAsync()
        );
        return rows;
    }

    /// <summary>Kurumun tercih satırları (kiracı bağlamıyla).</summary>
    public static async Task<List<WeeklySummaryPreference>> PreferencesAsync(
        this ApiFactory factory,
        TestTenant tenant
    )
    {
        List<WeeklySummaryPreference> rows = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            rows = await db.WeeklySummaryPreferences.AsNoTracking().ToListAsync()
        );
        return rows;
    }

    private static (bool Enabled, string Email) Read(JsonElement body) =>
        (body.GetProperty("enabled").GetBoolean(), body.GetProperty("email").GetString()!);

    [GeneratedRegex(@"/ozet-kapat#(\S+)")]
    private static partial Regex UnsubscribeLink();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
