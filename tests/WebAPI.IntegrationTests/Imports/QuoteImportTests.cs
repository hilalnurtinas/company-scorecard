using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using CompanyScorecard.Application.Common.Import;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.Infrastructure.Import;
using CompanyScorecard.TestSupport.Import;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using CompanyScorecard.WebAPI.IntegrationTests.Scorecard;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Imports;

/// <summary>
/// Spec 0022 — Excel'den açık teklif aktarımı: AC-1 (şablon), AC-2 (önizleme yazmaz; GÖNDERİLDİ, ardışık numara,
/// olaylar), AC-3 (hep-ya-hiç, sayaç ilerlemez, önizlemeden sonra rol değişikliği), AC-4 (alan kuralları), AC-5 (olası
/// tekrar ve onay), AC-6 (görünürlük, kazanma ve revizyon), AC-7 (dosya reddi). Uygulamanın saati 2026-12-06.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuoteImportTests(ApiFactory factory)
{
    public static readonly string[] Headers =
    [
        "Müşteri",
        "Konu",
        "Tutar",
        "Teklif tarihi",
        "Gönderim tarihi",
        "Geçerlilik tarihi",
        "Sorumlu",
        "Not",
    ];

    private async Task<(TestTenant Tenant, string Owner, HttpClient Client)> TenantAsync(
        string name,
        params string[] customers
    )
    {
        var tenant = await factory.AddTenantAsync(
            $"Teklif Aktarım {name} {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        var client = factory.CreateClient();
        var owner = await client.TokenForAsync(factory, tenant);
        foreach (var title in customers)
        {
            _ = await client.CreateCustomerOkAsync(owner, new { title });
        }

        return (tenant, owner, client);
    }

    private static byte[] File(params IReadOnlyList<object?>[] rows) =>
        XlsxBuilder.Build([Headers, .. rows]);

    private static async Task<HttpResponseMessage> ImportAsync(
        HttpClient client,
        string token,
        byte[] file,
        bool confirm = false
    ) =>
        await client.PostQuoteFileAsync(
            confirm ? "/api/quote-imports?confirmDuplicates=true" : "/api/quote-imports",
            token,
            file
        );

    private async Task<int> QuoteCountAsync(TestTenant tenant)
    {
        var count = 0;
        await factory.WithTenantDbAsync(tenant, async db => count = await db.Quotes.CountAsync());
        return count;
    }

    private async Task<IReadOnlyList<EventLogEntry>> EventsAsync(TestTenant tenant)
    {
        IReadOnlyList<EventLogEntry> events = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            events = await db.EventLog.AsNoTracking().OrderBy(e => e.Sequence).ToListAsync()
        );
        return events;
    }

    [Fact]
    public async Task Template_HasEightHeaders_RoundTrips()
    {
        var (_, owner, client) = await TenantAsync("Şablon", "Şablon Müşteri");
        using var response = await client.SendAsync(
            HttpMethod.Get,
            "/api/quote-imports/template",
            owner
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentDisposition!.FileNameStar.ShouldBe("teklif-sablonu.xlsx");
        using var stream = new MemoryStream(await response.Content.ReadAsByteArrayAsync());
        var read = new OpenXmlSpreadsheetReader().Read(stream, SpreadsheetLimits.Default);
        read.Header!.Cells.Values.Select(c => c.Text).ShouldBe(Headers);

        var preview = await client.QuotePreviewOkAsync(
            owner,
            File(["Şablon Müşteri", "Konu", "1.000,00", "01.12.2026"])
        );
        preview.GetProperty("valid").GetBoolean().ShouldBeTrue(preview.ToString());
    }

    [Fact]
    public async Task Preview_ValidFile_WritesNothing()
    {
        var (tenant, owner, client) = await TenantAsync(
            "Önizleme",
            "Dorukkaya İnşaat A.Ş.",
            "Çınar Mimarlık"
        );

        var preview = await client.QuotePreviewOkAsync(
            owner,
            File(
                [
                    "dorukkaya inşaat a.ş.",
                    "Şantiye aydınlatma",
                    "1.250.000,50",
                    "12.11.2026",
                    "14.11.2026",
                ],
                [
                    "Çınar Mimarlık",
                    "Ofis tesisatı",
                    395000.0,
                    new XlsxDate(new DateTime(2026, 11, 20)),
                ],
                ["ÇINAR MİMARLIK", "Bakım", "1000,4", "01.12.2026"]
            )
        );

        preview.GetProperty("valid").GetBoolean().ShouldBeTrue(preview.ToString());
        preview.GetProperty("quoteCount").GetInt32().ShouldBe(3);
        // 1.250.000,50 + 395.000 + 1.000,40 = 1.646.000,90 → 1646001.
        preview.GetProperty("totalWhole").GetString().ShouldBe("1646001");
        var first = preview.GetProperty("sample")[0];
        first.GetProperty("customerTitle").GetString().ShouldBe("Dorukkaya İnşaat A.Ş.");
        first.GetProperty("amountWhole").GetString().ShouldBe("1250001");
        first.GetProperty("sentDate").GetString().ShouldBe("2026-11-14");
        preview.GetProperty("sample")[1].GetProperty("sentDate").GetString().ShouldBe("2026-11-20");
        first.GetProperty("assigneeName").GetString().ShouldBe(tenant.UserName);
        (await QuoteCountAsync(tenant)).ShouldBe(0);
        (await EventsAsync(tenant)).Where(e => e.EntityType != "customer").ShouldBeEmpty();
    }

    [Fact]
    public async Task Import_ValidFile_CreatesSentQuotesInOrderWithEvents()
    {
        var (tenant, owner, client) = await TenantAsync("Aktar", "Karayel Lojistik", "Selvi Yapı");
        var existing = await client.SentAsync(
            owner,
            (await client.ListCustomersOkAsync(owner)).GetProperty("items")[0].Id(),
            "Önceden açılmış",
            new DateOnly(2026, 11, 1),
            new DateOnly(2026, 11, 2)
        );
        existing.GetProperty("number").GetString().ShouldBe("TKF-2026-001");

        using var response = await ImportAsync(
            client,
            owner,
            File(
                [
                    "Karayel Lojistik",
                    "Depo enerji izleme",
                    "612.400",
                    "02.12.2026",
                    "03.12.2026",
                    "31.12.2026",
                    null,
                    "Not metni",
                ],
                ["Selvi Yapı", "Konut zayıf akım", "2.180.000", "20.11.2026"],
                ["Karayel Lojistik", "Ek iş", "48.750,25", "05.12.2026", "06.12.2026"]
            )
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await response.ReadElementAsync()).GetProperty("importedCount").GetInt32().ShouldBe(3);
        Quote[] quotes = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            quotes = await db
                .Quotes.Include(q => q.Revisions)
                .OrderBy(q => q.Sequence)
                .ToArrayAsync()
        );
        quotes
            .Select(q => q.Number)
            .ShouldBe(["TKF-2026-001", "TKF-2026-002", "TKF-2026-003", "TKF-2026-004"]);
        var imported = quotes[1..];
        imported.ShouldAllBe(q => q.Status == QuoteStatus.Sent && q.CurrentRevisionNo == 0);
        imported
            .Select(q => q.CurrentRevision.Subject)
            .ShouldBe(["Depo enerji izleme", "Konut zayıf akım", "Ek iş"]);
        imported
            .Select(q => q.SentDate)
            .ShouldBe([
                new DateOnly(2026, 12, 3),
                new DateOnly(2026, 11, 20),
                new DateOnly(2026, 12, 6),
            ]);
        imported[0].CurrentRevision.ValidUntil.ShouldBe(new DateOnly(2026, 12, 31));
        imported[2].CurrentRevision.Amount.ShouldBe(48_750.25m);
        imported.ShouldAllBe(q => q.AssigneeUserId == tenant.UserId);
        imported.Select(q => q.CurrentRevision.SentDate).ShouldBe(imported.Select(q => q.SentDate));

        var events = await EventsAsync(tenant);
        foreach (var quote in imported)
        {
            events
                .Where(e => e.EntityId == quote.Id)
                .Select(e => e.Type)
                .ShouldBe([EventLogType.Created, EventLogType.Sent]);
            events
                .Single(e => e.EntityId == quote.Id && e.Type == EventLogType.Sent)
                .Date.ShouldBe(quote.SentDate);

            // Olay kaydı salt eklemedir: oluşturma olayı TASLAK'ı, gönderim olayı TASLAK → GÖNDERİLDİ'yi taşır
            // (fix-2 sonrası teklif eklenmeden gönderilir; review L-1).
            var created = events.Single(e =>
                e.EntityId == quote.Id && e.Type == EventLogType.Created
            );
            created.FromStatus.ShouldBeNull();
            created.ToStatus.ShouldBe(QuoteStatus.Draft);
            var sent = events.Single(e => e.EntityId == quote.Id && e.Type == EventLogType.Sent);
            sent.FromStatus.ShouldBe(QuoteStatus.Draft);
            sent.ToStatus.ShouldBe(QuoteStatus.Sent);
        }

        events
            .Where(e => e.Type == EventLogType.QuotesImported)
            .ShouldHaveSingleItem()
            .ItemCount.ShouldBe(3);
    }

    [Fact]
    public async Task Import_OneInvalidRow_WritesNothingAndCounterUnchanged()
    {
        var (tenant, owner, client) = await TenantAsync("Hep Ya Hiç", "Toprak Enerji");
        var rows = Enumerable
            .Range(1, 100)
            .Select(i =>
                (IReadOnlyList<object?>)
                    ["Toprak Enerji", $"Konu {i:D3}", i == 57 ? "0" : "1.000", "01.12.2026"]
            )
            .ToArray();

        using var response = await ImportAsync(client, owner, File(rows));

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await response.ReadElementAsync()).Errors().ShouldBe(["C58: Tutar 0'dan büyük olmalı."]);
        (await QuoteCountAsync(tenant)).ShouldBe(0);
        (await EventsAsync(tenant)).ShouldAllBe(e => e.EntityType == "customer");

        // Sayaç ilerlemedi: sonraki olağan teklif 001 alır.
        var customerId = (await client.ListCustomersOkAsync(owner)).GetProperty("items")[0].Id();
        var next = await client.DraftAsync(owner, customerId, "Sonraki", new DateOnly(2026, 12, 1));
        next.GetProperty("number").GetString().ShouldBe("TKF-2026-001");
    }

    [Fact]
    public async Task Import_AssigneeRoleChangedAfterPreview_WritesNothing()
    {
        var (tenant, owner, client) = await TenantAsync("Rol", "Mavikent Gıda");
        var sales = await factory.AddUserAsync(tenant, "Aktarım Satışçı", UserRole.Sales);
        var file = File([
            "Mavikent Gıda",
            "Soğuk oda",
            "80.000",
            "01.12.2026",
            null,
            null,
            sales.Email.ToUpperInvariant(),
        ]);
        (await client.QuotePreviewOkAsync(owner, file))
            .GetProperty("sample")[0]
            .GetProperty("assigneeName")
            .GetString()
            .ShouldBe("Aktarım Satışçı");

        await factory.WithTenantDbAsync(tenant, async db =>
            await db
                .Users.Where(u => u.Id == sales.UserId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, UserRole.Finance))
        );

        using var response = await ImportAsync(client, owner, file);
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await response.ReadElementAsync())
            .Errors()
            .ShouldBe(["G2: Bu e-postayla Sahip ya da Satış rolünde kullanıcı yok."]);
        (await QuoteCountAsync(tenant)).ShouldBe(0);
    }

    [Fact]
    public async Task Preview_FieldRules_ReportCellAddresses()
    {
        var (tenant, owner, client) = await TenantAsync("Kurallar", "İlgaz Tarım");
        var finance = await factory.AddUserAsync(tenant, "Kurallar Finans", UserRole.Finance);
        var other = await factory.AddTenantAsync(
            $"Teklif Aktarım Başka {CustomerRequests.NewToken()}",
            UserRole.Owner
        );

        var preview = await client.QuotePreviewOkAsync(
            owner,
            File(
                ["Olmayan Müşteri", "Konu", "1.000", "01.12.2026"],
                ["ilgaz tarım", null, "1.000", "01.12.2026"],
                ["İlgaz Tarım", new string('k', 201), "1.000", "01.12.2026"],
                ["İlgaz Tarım", "Negatif", "-5", "01.12.2026"],
                ["İlgaz Tarım", "Üç ondalık", "1,255", "01.12.2026"],
                ["İlgaz Tarım", "İngilizce", "1,250,000.50", "01.12.2026"],
                ["İlgaz Tarım", "Gelecek", "1.000", "07.12.2026"],
                ["İlgaz Tarım", "Gönderim önce", "1.000", "05.12.2026", "04.12.2026", "04.12.2026"],
                ["İlgaz Tarım", "Finans sorumlu", "1.000", "01.12.2026", null, null, finance.Email],
                ["İlgaz Tarım", "Başka kurum", "1.000", "01.12.2026", null, null, other.Email],
                [
                    "İlgaz Tarım",
                    "Uzun not",
                    "1.000",
                    "01.12.2026",
                    null,
                    null,
                    null,
                    new string('n', 2001),
                ],
                ["İlgaz Tarım", "Tarih biçimi", "1.000", "2026-12-01"],
                ["İlgaz Tarım", "Tarih yok", "1.000"],
                ["İlgaz Tarım", "Sayı tutar", 1500.5, "01.12.2026"]
            )
        );

        preview.GetProperty("valid").GetBoolean().ShouldBeFalse();
        preview
            .Errors()
            .ShouldBe([
                "A2: Bu unvanla müşteri yok. Önce müşteriyi açın ya da aktarın.",
                "B3: Konu zorunludur.",
                "B4: Konu en çok 200 karakter olabilir.",
                "C5: Tutar 0'dan büyük olmalı.",
                "C6: Tutar en çok 2 ondalık basamak içerebilir.",
                "C7: Tutarı 1.250.000,50 biçiminde girin.",
                "D8: Teklif tarihi bugünden ileri olamaz.",
                "E9: Gönderim tarihi teklif tarihinden önce olamaz.",
                "F9: Geçerlilik tarihi teklif tarihinden önce olamaz.",
                "G10: Bu e-postayla Sahip ya da Satış rolünde kullanıcı yok.",
                "G11: Bu e-postayla Sahip ya da Satış rolünde kullanıcı yok.",
                "H12: Not en çok 2.000 karakter olabilir.",
                "D13: Teklif tarihi GG.AA.YYYY biçiminde olmalı.",
                "D14: Teklif tarihi zorunludur.",
            ]);
    }

    [Fact]
    public async Task Duplicates_WarnedAndRequireConfirmation()
    {
        var (tenant, owner, client) = await TenantAsync("Tekrar", "Akasya Peyzaj");
        var file = File(
            ["Akasya Peyzaj", "Park aydınlatma", "148.750", "29.11.2026", "30.11.2026"],
            ["Akasya Peyzaj", "Bahçe sulama", "12.000", "01.12.2026"]
        );
        using (var first = await ImportAsync(client, owner, file))
        {
            first.StatusCode.ShouldBe(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
        }

        // Aynı dosya ikinci kez: bütün satırlar olası tekrar (mevcut numarayla); onaysız aktarım reddedilir.
        var preview = await client.QuotePreviewOkAsync(owner, file);
        preview.GetProperty("valid").GetBoolean().ShouldBeTrue();
        preview
            .GetProperty("duplicates")
            .EnumerateArray()
            .Select(d =>
                $"{d.GetProperty("cell").GetString()}: {d.GetProperty("message").GetString()}"
            )
            .ShouldBe([
                "A2: Kurumda aynı müşteri, konu, tutar ve teklif tarihiyle bir teklif var (TKF-2026-001).",
                "A3: Kurumda aynı müşteri, konu, tutar ve teklif tarihiyle bir teklif var (TKF-2026-002).",
            ]);
        using (var unconfirmed = await ImportAsync(client, owner, file))
        {
            unconfirmed.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            (await unconfirmed.ReadElementAsync())
                .GetProperty("duplicates")
                .GetArrayLength()
                .ShouldBe(2);
        }

        (await QuoteCountAsync(tenant)).ShouldBe(2);
        using (var confirmed = await ImportAsync(client, owner, file, confirm: true))
        {
            confirmed.StatusCode.ShouldBe(
                HttpStatusCode.OK,
                await confirmed.Content.ReadAsStringAsync()
            );
        }

        (await QuoteCountAsync(tenant)).ShouldBe(4);
    }

    [Fact]
    public async Task ImportedQuotes_VisibleInPipelineScorecardAndWinnable()
    {
        var (_, owner, client) = await TenantAsync("Görünürlük", "Poyraz Elektrik");
        using (
            var response = await ImportAsync(
                client,
                owner,
                File(
                    ["Poyraz Elektrik", "Trafo bakım", "100.000", "16.11.2026", "16.11.2026"],
                    ["Poyraz Elektrik", "Pano yenileme", "50.000,50", "26.11.2026", "26.11.2026"]
                )
            )
        )
        {
            response.StatusCode.ShouldBe(
                HttpStatusCode.OK,
                await response.Content.ReadAsStringAsync()
            );
        }

        // Ortalama yaş gönderim tarihinden: (20 + 10) / 2 = 15 gün.
        var summary = await client.SummaryOkAsync(owner);
        summary.GetProperty("openCount").GetInt32().ShouldBe(2);
        summary.GetProperty("openTotalWhole").GetString().ShouldBe("150001");
        summary.GetProperty("averageAgeDays").GetInt32().ShouldBe(15);
        var scorecard = await client.ScorecardOkAsync(owner);
        scorecard.PipelineCard().GetProperty("openCount").GetInt32().ShouldBe(2);

        var customerId = (await client.ListCustomersOkAsync(owner)).GetProperty("items")[0].Id();
        var listed = await client.ListQuotesOkAsync(owner, customerId: customerId);
        listed.GetProperty("total").GetInt32().ShouldBe(2);

        var first = listed
            .GetProperty("items")
            .EnumerateArray()
            .First(q => q.GetProperty("subject").GetString() == "Trafo bakım");
        var quote = await client.GetQuoteOkAsync(owner, first.Id());
        _ = await client.WinOkAsync(owner, quote, new DateOnly(2026, 12, 5));
        var second = listed
            .GetProperty("items")
            .EnumerateArray()
            .First(q => q.GetProperty("subject").GetString() == "Pano yenileme");
        var revised = await client.OpenRevisionOkAsync(
            owner,
            await client.GetQuoteOkAsync(owner, second.Id()),
            new DateOnly(2026, 12, 6)
        );
        revised.GetProperty("status").GetString().ShouldBe("revised");
    }

    [Fact]
    public async Task Preview_RejectedFiles_WriteNothing()
    {
        var (tenant, owner, client) = await TenantAsync("Ret", "Ret Müşteri");
        var valid = File(["Ret Müşteri", "Konu", "1.000", "01.12.2026"]);
        (byte[] File, string Message)[] cases =
        [
            (
                XlsxBuilder.WithMacro(valid),
                "Dosya okunamadı. Yalnız .xlsx biçiminde, makrosuz Excel dosyası yükleyin."
            ),
            (
                "Müşteri;Konu\nA;B\n"u8.ToArray(),
                "Dosya okunamadı. Yalnız .xlsx biçiminde, makrosuz Excel dosyası yükleyin."
            ),
            (
                XlsxBuilder.Build([
                    ["Müşteri", "Konu", "Tutar"],
                    ["Ret Müşteri", "K", "1"],
                ]),
                "Başlık satırında Teklif tarihi sütunu yok."
            ),
            (XlsxBuilder.Build([Headers]), "Dosyada aktarılacak satır yok."),
            (
                File([
                    new XlsxFormula("CONCAT(\"Ret\",\" Müşteri\")", "Ret Müşteri"),
                    "Konu",
                    "1.000",
                    "01.12.2026",
                ]),
                string.Empty
            ),
        ];

        foreach (var (file, message) in cases[..4])
        {
            using var preview = await client.PostQuoteFileAsync(
                "/api/quote-imports/preview",
                owner,
                file
            );
            (await preview.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "import.file_rejected"))
                .GetProperty("title")
                .GetString()
                .ShouldBe(message);
        }

        (await client.QuotePreviewOkAsync(owner, cases[4].File))
            .Errors()
            .ShouldBe(["A2: Formül içeren hücre kabul edilmez."]);
        (await QuoteCountAsync(tenant)).ShouldBe(0);
    }

    // Review 1 H-1: Excel sayı hücresini 17 basamakla yazabilir; tutar 15 basamağa yuvarlanarak okunur ve saklanır.
    // Gerçekten 3 ondalıklı değer yine reddedilir.
    [Fact]
    public async Task NumberCellAmounts_ReadAtExcelPrecision()
    {
        var (tenant, owner, client) = await TenantAsync("Kayan Nokta", "Kuzey Enerji");
        var preview = await client.QuotePreviewOkAsync(
            owner,
            File(
                ["Kuzey Enerji", "Bir", new XlsxRawNumber("1250000.3500000001"), "01.12.2026"],
                ["Kuzey Enerji", "İki", new XlsxRawNumber("4.0999999999999996"), "01.12.2026"],
                ["Kuzey Enerji", "Üç", new XlsxRawNumber("0.070000000000000007"), "01.12.2026"],
                ["Kuzey Enerji", "Dört", new XlsxRawNumber("1.0049999999999999"), "01.12.2026"]
            )
        );
        preview.Errors().ShouldBe(["C5: Tutar en çok 2 ondalık basamak içerebilir."]);

        using var response = await ImportAsync(
            client,
            owner,
            File(
                ["Kuzey Enerji", "Bir", new XlsxRawNumber("1250000.3500000001"), "01.12.2026"],
                ["Kuzey Enerji", "İki", new XlsxRawNumber("4.0999999999999996"), "01.12.2026"],
                [
                    "Kuzey Enerji",
                    "Üç",
                    new XlsxRawNumber("0.070000000000000007"),
                    new XlsxCustomDate(new DateTime(2026, 12, 2)),
                ]
            )
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        Quote[] quotes = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            quotes = await db
                .Quotes.Include(q => q.Revisions)
                .OrderBy(q => q.Sequence)
                .ToArrayAsync()
        );
        quotes.Select(q => q.CurrentRevision.Amount).ShouldBe([1_250_000.35m, 4.10m, 0.07m]);
        // Review 1 M-1: özel biçimli tarih hücresi teklif tarihi olarak kabul edilir.
        quotes[2].CurrentRevision.QuoteDate.ShouldBe(new DateOnly(2026, 12, 2));
    }

    // Review 1 L-1: sorumlu boşken aktaran sorumlu olur; güncel rolü Sahip/Satış değilse (eski token) aktarım reddedilir.
    [Fact]
    public async Task ImporterNoLongerEligible_Forbidden_NothingWritten()
    {
        var (tenant, owner, client) = await TenantAsync("Eski Token", "Lodos Gıda");
        var sales = await factory.AddUserAsync(tenant, "Eski Token Satış", UserRole.Sales);
        var salesToken = await client.TokenForAsync(factory, sales);
        await factory.WithTenantDbAsync(tenant, async db =>
            await db
                .Users.Where(u => u.Id == sales.UserId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, UserRole.Finance))
        );

        using var response = await ImportAsync(
            client,
            salesToken,
            File(["Lodos Gıda", "Konu", "1.000", "01.12.2026"])
        );

        await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
        (await QuoteCountAsync(tenant)).ShouldBe(0);
    }
}

internal static class QuoteImportRequests
{
    public static async Task<HttpResponseMessage> PostQuoteFileAsync(
        this HttpClient client,
        string url,
        string? token,
        byte[] file,
        string fileName = "acik-teklifler.xlsx"
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        var content = new MultipartFormDataContent();
        var part = new ByteArrayContent(file);
        part.Headers.ContentType = new MediaTypeHeaderValue(ImportRequests.XlsxType);
        content.Add(part, "file", fileName);
        request.Content = content;
        return await client.SendAsync(request);
    }

    public static async Task<JsonElement> QuotePreviewOkAsync(
        this HttpClient client,
        string token,
        byte[] file
    )
    {
        using var response = await client.PostQuoteFileAsync(
            "/api/quote-imports/preview",
            token,
            file
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.ReadElementAsync();
    }
}
