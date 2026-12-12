using System.Net;
using System.Text.Json;
using CompanyScorecard.Application.Common.Import;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Expenses;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.Infrastructure.Import;
using CompanyScorecard.TestSupport.Import;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Expenses;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Scorecard;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Imports;

/// <summary>
/// Spec 0023 — Excel'den gider aktarımı: AC-1 (şablon), AC-2 (önizleme yazmaz; gider ve olaylar, geçmiş ay işareti),
/// AC-3 (hep-ya-hiç, arada silinen kategori), AC-4 (alan kuralları), AC-5 (olası tekrar), AC-6 (görünürlük ve karne),
/// AC-7 (dosya reddi). Uygulamanın saati 2026-12-06; seçilebilir aylar 2025-01 … 2027-12.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ExpenseImportTests(ApiFactory factory)
{
    public static readonly string[] Headers = ["Tarih", "Kategori", "Tutar", "Açıklama"];

    private async Task<(TestTenant Tenant, string Owner, HttpClient Client)> TenantAsync(
        string name
    )
    {
        var client = factory.CreateClient();
        var (tenant, owner) = await client.ExpenseTenantAsync(factory, $"Gider Aktarım {name}");
        return (tenant, owner, client);
    }

    private static byte[] File(params IReadOnlyList<object?>[] rows) =>
        XlsxBuilder.Build([Headers, .. rows]);

    private async Task<int> ExpenseCountAsync(TestTenant tenant) =>
        await factory.ExpenseCountAsync(tenant);

    private async Task<IReadOnlyList<EventLogEntry>> EventsAsync(TestTenant tenant)
    {
        IReadOnlyList<EventLogEntry> events = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            events = await db.EventLog.AsNoTracking().OrderBy(e => e.Sequence).ToListAsync()
        );
        return events;
    }

    [Fact]
    public async Task Template_HasFourHeaders_RoundTrips()
    {
        var (_, owner, client) = await TenantAsync("Şablon");
        using var response = await Customers.CustomerRequests.SendAsync(
            client,
            HttpMethod.Get,
            "/api/expense-imports/template",
            owner
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentDisposition!.FileNameStar.ShouldBe("gider-sablonu.xlsx");
        using var stream = new MemoryStream(await response.Content.ReadAsByteArrayAsync());
        var read = new OpenXmlSpreadsheetReader().Read(stream, SpreadsheetLimits.Default);
        read.Header!.Cells.Values.Select(c => c.Text).ShouldBe(Headers);

        var preview = await client.ExpensePreviewOkAsync(
            owner,
            File(["01.12.2026", "Personel", "1.000,00"])
        );
        preview.GetProperty("valid").GetBoolean().ShouldBeTrue(preview.ToString());
    }

    [Fact]
    public async Task Preview_ValidFile_WritesNothing()
    {
        var (tenant, owner, client) = await TenantAsync("Önizleme");

        var preview = await client.ExpensePreviewOkAsync(
            owner,
            File(
                ["02.11.2026", "personel", "298.400,50", "Kasım maaşları"],
                [new XlsxDate(new DateTime(2026, 12, 1)), "Ofis ve operasyon", 46000.0],
                ["05.12.2026", "PAZARLAMA", "18.750", null]
            )
        );

        preview.GetProperty("valid").GetBoolean().ShouldBeTrue(preview.ToString());
        preview.GetProperty("expenseCount").GetInt32().ShouldBe(3);
        // 298.400,50 + 46.000 + 18.750 = 363.150,50 → 363151.
        preview.GetProperty("totalWhole").GetString().ShouldBe("363151");
        preview.GetProperty("pastCount").GetInt32().ShouldBe(1);
        var first = preview.GetProperty("sample")[0];
        first.GetProperty("categoryName").GetString().ShouldBe("Personel");
        first.GetProperty("amountWhole").GetString().ShouldBe("298401");
        (await ExpenseCountAsync(tenant)).ShouldBe(0);
    }

    [Fact]
    public async Task Import_ValidFile_CreatesExpensesWithEvents()
    {
        var (tenant, owner, client) = await TenantAsync("Aktar");

        using var response = await client.PostExpenseFileAsync(
            "/api/expense-imports",
            owner,
            File(
                ["02.11.2026", "Personel", "298.400,50", "Kasım maaşları"],
                ["01.12.2026", "Ofis ve operasyon", new XlsxRawNumber("46000.000000000007")],
                ["05.12.2026", "Pazarlama", "18.750", "  Fuar   standı "],
                // Excel 17 basamakla yazar: 4,1 → 4.0999999999999996; kuruşu kuruşuna 4,10 saklanır (AC-4).
                ["06.12.2026", "Pazarlama", new XlsxRawNumber("4.0999999999999996"), "Kırtasiye"]
            )
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await Customers.CustomerRequests.ReadElementAsync(response))
            .GetProperty("importedCount")
            .GetInt32()
            .ShouldBe(4);
        Expense[] expenses = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            expenses = await db.Expenses.AsNoTracking().OrderBy(e => e.Date).ToArrayAsync()
        );
        expenses.Select(e => e.Amount).ShouldBe([298_400.50m, 46_000m, 18_750m, 4.10m]);
        expenses.ShouldAllBe(e => e.RecurrenceId == null);
        expenses[2].Description.ShouldBe("Fuar   standı"); // 0019: yalnız baş ve son kırpılır

        var events = await EventsAsync(tenant);
        var added = events.Where(e => e.Type == EventLogType.ExpenseAdded).ToArray();
        added.Length.ShouldBe(4);
        added.Single(e => e.Date == new DateOnly(2026, 11, 2)).PastMonthCorrection.ShouldBe(true);
        added
            .Where(e => e.Date!.Value.Month == 12)
            .ShouldAllBe(e => e.PastMonthCorrection == false);
        events
            .Where(e => e.Type == EventLogType.ExpensesImported)
            .ShouldHaveSingleItem()
            .ItemCount.ShouldBe(4);
    }

    [Fact]
    public async Task Import_OneInvalidRow_WritesNothing()
    {
        var (tenant, owner, client) = await TenantAsync("Hep Ya Hiç");
        var rows = Enumerable
            .Range(1, 100)
            .Select(i =>
                (IReadOnlyList<object?>)
                    ["01.12.2026", "Personel", i == 57 ? "0" : "1.000", $"Satır {i}"]
            )
            .ToArray();

        using var response = await client.PostExpenseFileAsync(
            "/api/expense-imports",
            owner,
            File(rows)
        );

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await Customers.CustomerRequests.ReadElementAsync(response))
            .Errors()
            .ShouldBe(["C58: Tutar 0'dan büyük, en çok iki ondalıklı bir tutar olmalı."]);
        (await ExpenseCountAsync(tenant)).ShouldBe(0);
        (await EventsAsync(tenant)).ShouldNotContain(e => e.EntityType == "expense_import");
    }

    [Fact]
    public async Task Import_CategoryDeletedAfterPreview_WritesNothing()
    {
        var (tenant, owner, client) = await TenantAsync("Silinen Kategori");
        var categories = await client.CategoryIdsAsync(owner);
        var file = File(["01.12.2026", "Personel", "1.000"], ["02.12.2026", "Pazarlama", "500"]);
        (await client.ExpensePreviewOkAsync(owner, file))
            .GetProperty("valid")
            .GetBoolean()
            .ShouldBeTrue();

        using (var deleted = await client.DeleteCategoryAsync(owner, categories["Pazarlama"]))
        {
            deleted.IsSuccessStatusCode.ShouldBeTrue(await deleted.Content.ReadAsStringAsync());
        }

        using var response = await client.PostExpenseFileAsync("/api/expense-imports", owner, file);
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await Customers.CustomerRequests.ReadElementAsync(response))
            .Errors()
            .ShouldBe(["B3: Bu adla gider kategorisi yok. Önce Giderler ekranında açın."]);
        (await ExpenseCountAsync(tenant)).ShouldBe(0);
    }

    [Fact]
    public async Task Preview_FieldRules_ReportCellAddresses()
    {
        var (_, owner, client) = await TenantAsync("Kurallar");
        var (_, other) = await client.ExpenseTenantAsync(factory, "Gider Aktarım Başka Kurum");
        using (var created = await client.CreateCategoryAsync(other, "Başka Kurumun Kategorisi"))
        {
            created.IsSuccessStatusCode.ShouldBeTrue(await created.Content.ReadAsStringAsync());
        }

        var preview = await client.ExpensePreviewOkAsync(
            owner,
            File(
                [null, "Personel", "1.000"],
                ["01.12.2024", "Personel", "1.000"],
                ["2026-12-01", "Personel", "1.000"],
                ["01.12.2026", "Olmayan Kategori", "1.000"],
                ["01.12.2026", "Başka Kurumun Kategorisi", "1.000"],
                ["01.12.2026", "  ofİs ve operasyon ", "1.000"],
                ["01.12.2026", "Personel", "-5"],
                ["01.12.2026", "Personel", "1,255"],
                ["01.12.2026", "Personel", new XlsxRawNumber("1.0049999999999999")],
                ["01.12.2026", "Personel", 1500.5],
                ["01.12.2026", "Personel", "1.000", new string('a', 201)]
            )
        );

        preview.GetProperty("valid").GetBoolean().ShouldBeFalse();
        preview
            .Errors()
            .ShouldBe([
                "A2: Tarih seçin.",
                "A3: Tarih geçen yılın başından gelecek yılın sonuna kadar olabilir.",
                "A4: Tarih GG.AA.YYYY biçiminde olmalı.",
                "B5: Bu adla gider kategorisi yok. Önce Giderler ekranında açın.",
                "B6: Bu adla gider kategorisi yok. Önce Giderler ekranında açın.",
                "C8: Tutar 0'dan büyük, en çok iki ondalıklı bir tutar olmalı.",
                "C9: Tutar 0'dan büyük, en çok iki ondalıklı bir tutar olmalı.",
                "C10: Tutar 0'dan büyük, en çok iki ondalıklı bir tutar olmalı.",
                "D12: Açıklama en fazla 200 karakter olabilir.",
            ]);
    }

    [Fact]
    public async Task Duplicates_WarnedAndRequireConfirmation()
    {
        var (tenant, owner, client) = await TenantAsync("Tekrar");
        var file = File(
            ["01.12.2026", "Personel", "310.000", "Aralık maaşları"],
            ["02.12.2026", "Pazarlama", "30.000"]
        );
        using (var first = await client.PostExpenseFileAsync("/api/expense-imports", owner, file))
        {
            first.StatusCode.ShouldBe(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
        }

        var preview = await client.ExpensePreviewOkAsync(owner, file);
        preview
            .GetProperty("duplicates")
            .EnumerateArray()
            .Select(d =>
                $"{d.GetProperty("cell").GetString()}: {d.GetProperty("message").GetString()}"
            )
            .ShouldBe([
                "A2: Kurumda aynı tarih, kategori, tutar ve açıklamayla bir gider var.",
                "A3: Kurumda aynı tarih, kategori, tutar ve açıklamayla bir gider var.",
            ]);
        using (
            var unconfirmed = await client.PostExpenseFileAsync("/api/expense-imports", owner, file)
        )
        {
            unconfirmed.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        }

        (await ExpenseCountAsync(tenant)).ShouldBe(2);
        using (
            var confirmed = await client.PostExpenseFileAsync(
                "/api/expense-imports?confirmDuplicates=true",
                owner,
                file
            )
        )
        {
            confirmed.StatusCode.ShouldBe(
                HttpStatusCode.OK,
                await confirmed.Content.ReadAsStringAsync()
            );
        }

        (await ExpenseCountAsync(tenant)).ShouldBe(4);
    }

    [Fact]
    public async Task ImportedExpenses_VisibleInMonthAndScorecard_Editable()
    {
        var (_, owner, client) = await TenantAsync("Görünürlük");
        using (
            var response = await client.PostExpenseFileAsync(
                "/api/expense-imports",
                owner,
                File(
                    ["03.12.2026", "Personel", "310.000", "Aralık maaşları"],
                    ["05.12.2026", "Pazarlama", "30.000,20"],
                    ["10.11.2026", "Ofis ve operasyon", "46.000"]
                )
            )
        )
        {
            response.StatusCode.ShouldBe(
                HttpStatusCode.OK,
                await response.Content.ReadAsStringAsync()
            );
        }

        var month = await client.MonthOkAsync(owner, "2026-12");
        month.Items("expenses").Count().ShouldBe(2);
        month.Str("totalWhole").ShouldBe("340000");
        month
            .Items("byCategory")
            .Select(c => c.Str("categoryName"))
            .ShouldBe(["Personel", "Pazarlama"]);

        var scorecard = await client.ScorecardOkAsync(owner);
        Quotes.QuoteRequests.Text(scorecard.IncomeCard(), "expenseWhole").ShouldBe("340000");
        scorecard.GetProperty("expenses").GetArrayLength().ShouldBe(2);
        scorecard.FlaggedPeriods().ShouldBe(["2026-11"]);

        var imported = month.Items("expenses").First(e => e.Str("categoryName") == "Pazarlama");
        using var update = await client.UpdateAsync(
            owner,
            imported.Id(),
            "2026-12-05",
            imported.GetProperty("categoryId").GetGuid(),
            "31.000,00",
            null,
            imported.Ver()
        );
        update.StatusCode.ShouldBe(HttpStatusCode.OK, await update.Content.ReadAsStringAsync());

        // Aktarılan gider olağan yoldan silinebilir (AC-6).
        var other = month.Items("expenses").First(e => e.Str("categoryName") == "Personel");
        using (var deleted = await client.DeleteAsync(owner, other.Id(), other.Ver()))
        {
            deleted.IsSuccessStatusCode.ShouldBeTrue(await deleted.Content.ReadAsStringAsync());
        }

        (await client.MonthOkAsync(owner, "2026-12"))
            .Items("expenses")
            .Select(e => e.Str("categoryName"))
            .ShouldBe(["Pazarlama"]);
    }

    [Fact]
    public async Task Preview_RejectedFiles_WriteNothing()
    {
        var (tenant, owner, client) = await TenantAsync("Ret");
        var valid = File(["01.12.2026", "Personel", "1.000"]);
        (byte[] File, string Message)[] cases =
        [
            (
                XlsxBuilder.WithMacro(valid),
                "Dosya okunamadı. Yalnız .xlsx biçiminde, makrosuz Excel dosyası yükleyin."
            ),
            (
                "Tarih;Kategori\n01.12.2026;Personel\n"u8.ToArray(),
                "Dosya okunamadı. Yalnız .xlsx biçiminde, makrosuz Excel dosyası yükleyin."
            ),
            (
                XlsxBuilder.Build([
                    ["Tarih", "Kategori"],
                    ["01.12.2026", "Personel"],
                ]),
                "Başlık satırında Tutar sütunu yok."
            ),
            (XlsxBuilder.Build([Headers]), "Dosyada aktarılacak satır yok."),
        ];
        foreach (var (file, message) in cases)
        {
            using var preview = await client.PostExpenseFileAsync(
                "/api/expense-imports/preview",
                owner,
                file
            );
            (
                await Customers.CustomerRequests.ShouldBeProblemAsync(
                    preview,
                    HttpStatusCode.BadRequest,
                    "import.file_rejected"
                )
            )
                .GetProperty("title")
                .GetString()
                .ShouldBe(message);
        }

        (
            await client.ExpensePreviewOkAsync(
                owner,
                File([
                    "01.12.2026",
                    new XlsxFormula("CONCAT(\"Per\",\"sonel\")", "Personel"),
                    "1.000",
                ])
            )
        )
            .Errors()
            .ShouldBe(["B2: Formül içeren hücre kabul edilmez."]);
        (await ExpenseCountAsync(tenant)).ShouldBe(0);
    }
}

internal static class ExpenseImportRequests
{
    public static Task<HttpResponseMessage> PostExpenseFileAsync(
        this HttpClient client,
        string url,
        string? token,
        byte[] file,
        string fileName = "gider-dokumu.xlsx"
    ) => client.PostQuoteFileAsync(url, token, file, fileName);

    public static async Task<JsonElement> ExpensePreviewOkAsync(
        this HttpClient client,
        string token,
        byte[] file
    )
    {
        using var response = await client.PostExpenseFileAsync(
            "/api/expense-imports/preview",
            token,
            file
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await Customers.CustomerRequests.ReadElementAsync(response);
    }
}
