using System.Net;
using System.Text.Json;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0008 uçları için istek yardımcıları: revizyon açma ve gönderme (geçiş ucu), taslak sürümün
/// düzenlenmesi, sürüm listesi ve tek sürüm; sürümlerin veritabanından (kiracı bağlamıyla) okunması.
/// </summary>
internal static class QuoteRevisionRequests
{
    public const string Revised = "revised";

    public static Task<HttpResponseMessage> GetRevisionsAsync(
        this HttpClient client,
        string? token,
        Guid id
    ) => client.SendAsync(HttpMethod.Get, $"{QuoteRequests.BasePath}/{id}/revisions", token);

    public static Task<HttpResponseMessage> GetRevisionAsync(
        this HttpClient client,
        string? token,
        Guid id,
        int no
    ) => client.SendAsync(HttpMethod.Get, $"{QuoteRequests.BasePath}/{id}/revisions/{no}", token);

    public static async Task<JsonElement[]> RevisionsOkAsync(
        this HttpClient client,
        string token,
        Guid id
    )
    {
        using var response = await client.GetRevisionsAsync(token, id);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return [.. (await response.ReadElementAsync()).EnumerateArray()];
    }

    public static async Task<JsonElement> RevisionOkAsync(
        this HttpClient client,
        string token,
        Guid id,
        int no
    )
    {
        using var response = await client.GetRevisionAsync(token, id, no);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }

    /// <summary>Sürüm listesinin ham metni (değişmediğini karşılaştırmak için).</summary>
    public static async Task<string> RevisionsRawAsync(
        this HttpClient client,
        string token,
        Guid id
    ) => string.Join("\n", (await client.RevisionsOkAsync(token, id)).Select(r => r.GetRawText()));

    /// <summary>Revizyon açar (bugünün tarihiyle, plan A-5), 200 bekler.</summary>
    public static Task<JsonElement> OpenRevisionOkAsync(
        this HttpClient client,
        string token,
        JsonElement quote,
        DateOnly today
    ) => client.TransitionOkAsync(token, quote, Revised, today);

    /// <summary>Revizyonu verilen tarihte gönderir, 200 bekler.</summary>
    public static Task<JsonElement> SendRevisionOkAsync(
        this HttpClient client,
        string token,
        JsonElement quote,
        DateOnly sentDate
    ) => client.TransitionOkAsync(token, quote, "sent", sentDate);

    /// <summary>
    /// Taslak sürümün düzenleme gövdesi: teklif düzeyindeki alanlar (müşteri, sorumlu, teklif tarihi)
    /// okunan tekliften, sürüm alanları verilen değerlerden.
    /// </summary>
    public static Dictionary<string, object?> RevisionBody(
        JsonElement quote,
        string subject,
        string amount,
        DateOnly? validUntil = null,
        string? note = null
    ) =>
        QuoteRequests
            .UpdateBodyFrom(quote)
            .With("subject", subject)
            .With("amount", amount)
            .With("validUntil", validUntil?.Iso())
            .With("note", note);

    /// <summary>Taslak sürümü düzenler, 200 bekler.</summary>
    public static Task<JsonElement> UpdateRevisionOkAsync(
        this HttpClient client,
        string token,
        JsonElement quote,
        string subject,
        string amount,
        DateOnly? validUntil = null,
        string? note = null
    ) =>
        client.UpdateQuoteOkAsync(
            token,
            quote.Id(),
            RevisionBody(quote, subject, amount, validUntil, note)
        );

    /// <summary>Gönderilmiş (R0) teklif açar ve R1 revizyonunu açar: REVİZYONDA.</summary>
    public static async Task<JsonElement> RevisedAsync(
        this HttpClient client,
        string token,
        Guid customerId,
        string subject,
        DateOnly sentDate,
        DateOnly today,
        string amount = "100.000"
    )
    {
        var sent = await client.SentAsync(token, customerId, subject, sentDate, sentDate, amount);
        return await client.OpenRevisionOkAsync(token, sent, today);
    }

    public static JsonElement Draft(this JsonElement quote) => quote.GetProperty("draftRevision");

    /// <summary>Teklifin sürüm satırları (kiracı bağlamıyla, numara sırasıyla).</summary>
    public static async Task<List<Domain.Quotes.QuoteRevision>> RevisionRowsAsync(
        this ApiFactory factory,
        TestTenant tenant,
        Guid quoteId
    )
    {
        List<Domain.Quotes.QuoteRevision> rows = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            rows = await db
                .QuoteRevisions.AsNoTracking()
                .Where(r => r.QuoteId == quoteId)
                .OrderBy(r => r.RevisionNo)
                .ToListAsync()
        );
        return rows;
    }

    /// <summary>Sürüm satırlarının karşılaştırılabilir özeti (tüm saklanan alanlar).</summary>
    public static string[] Snapshot(this IEnumerable<Domain.Quotes.QuoteRevision> rows) =>
        [
            .. rows.Select(r =>
                string.Join(
                    '|',
                    r.Id,
                    r.RevisionNo,
                    r.Subject,
                    r.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    r.QuoteDate.Iso(),
                    r.ValidUntil?.Iso(),
                    r.Note,
                    r.SentDate?.Iso(),
                    r.CreatedAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture)
                )
            ),
        ];
}
