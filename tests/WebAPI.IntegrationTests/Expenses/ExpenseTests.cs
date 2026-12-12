using System.Net;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Expenses;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace CompanyScorecard.WebAPI.IntegrationTests.Expenses;

/// <summary>
/// Spec 0019 — Giderler: ekleme, sınırlar, düzenleme ve silme, kategori özeti, kategoriler, tekrar ve öneriler,
/// geçmiş ay ve olay kaydı, KVKK, eşzamanlılık, performans. Saat <see cref="ApiFactory.Clock"/>: 6 Aralık 2026
/// 09:00Z (İstanbul'da Aralık 2026).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ExpenseTests(ApiFactory factory)
{
    private const string December = "2026-12";
    private const string AmountInvalid =
        "Tutar 0'dan büyük, en çok iki ondalıklı bir tutar olmalı.";

    [Fact]
    public async Task AddExpense_AppearsInListTotalAndSummary()
    {
        using var client = factory.CreateClient();
        var (_, owner) = await client.ExpenseTenantAsync(factory, "Gider Ekle");
        var categories = await client.CategoryIdsAsync(owner);

        var created = await client.CreateOkAsync(
            owner,
            "2026-12-03",
            categories["Personel"],
            "85.000,50",
            "Aralık maaşları"
        );
        created.Str("amount").ShouldBe("85000.50");
        created.Str("amountWhole").ShouldBe("85001");
        created.Str("period").ShouldBe(December);
        created.GetProperty("pastPeriod").GetBoolean().ShouldBeFalse();

        var month = await client.MonthOkAsync(owner, December);
        month.Rows().ShouldBe([("2026-12-03", "Personel", "85001", "Aralık maaşları")]);
        (month.Str("total"), month.Str("totalWhole")).ShouldBe(("85000.50", "85001"));
        month
            .Items("byCategory")
            .Select(c =>
                (
                    c.Str("categoryName"),
                    c.Str("amountWhole"),
                    c.GetProperty("sharePercent").GetInt32()
                )
            )
            .ShouldBe([("Personel", "85001", 100)]);
        (
            month.Str("currentPeriod"),
            month.Str("selectableFrom"),
            month.Str("selectableTo")
        ).ShouldBe((December, "2025-01", "2027-12"));

        // Ay verilmezse bu ay.
        (await client.MonthOkAsync(owner)).Str("period").ShouldBe(December);
    }

    public static TheoryData<string?, string?, bool, string, string> InvalidFields =>
        new()
        {
            { null, "100", true, "date", "Tarih seçin." },
            {
                "2024-12-31",
                "100",
                true,
                "date",
                "Tarih geçen yılın başından gelecek yılın sonuna kadar olabilir."
            },
            {
                "2028-01-01",
                "100",
                true,
                "date",
                "Tarih geçen yılın başından gelecek yılın sonuna kadar olabilir."
            },
            { "2026-12-03", "100", false, "categoryId", "Kategori seçin." },
            { "2026-12-03", "0", true, "amount", AmountInvalid },
            { "2026-12-03", "-5", true, "amount", AmountInvalid },
            { "2026-12-03", "12.500,505", true, "amount", AmountInvalid },
            { "2026-12-03", "on iki", true, "amount", AmountInvalid },
            { "2026-12-03", "", true, "amount", AmountInvalid },
            { "2026-12-03", null, true, "amount", AmountInvalid },
            {
                "2026-12-03",
                "1.000.000.000.000,00",
                true,
                "amount",
                "Tutar en fazla ₺999.999.999.999,99 olabilir."
            },
        };

    [Theory]
    [MemberData(nameof(InvalidFields))]
    public async Task AddExpense_InvalidFields_RejectedNothingWritten(
        string? date,
        string? amount,
        bool withCategory,
        string field,
        string message
    )
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.ExpenseTenantAsync(factory, "Gider Sınır");
        var category = (await client.CategoryIdsAsync(owner))["Pazarlama"];

        using var response = await client.CreateAsync(
            owner,
            ExpenseRequests.Body(date, withCategory ? category : null, amount)
        );
        var problem = await response.ShouldBeProblemAsync(
            HttpStatusCode.BadRequest,
            "request.validation_failed"
        );
        problem
            .GetProperty("errors")
            .GetProperty(field)
            .EnumerateArray()
            .Select(e => e.GetString())
            .ShouldContain(message);
        (await factory.ExpenseCountAsync(tenant)).ShouldBe(0);
        (await factory.ExpenseEventsAsync(tenant)).ShouldBeEmpty();
    }

    [Fact]
    public async Task AddExpense_BoundaryAmountsAndDescription()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.ExpenseTenantAsync(factory, "Gider Sınır Kabul");
        var category = (await client.CategoryIdsAsync(owner))["Pazarlama"];

        (await client.CreateOkAsync(owner, "2026-12-01", category, "0,01"))
            .Str("amount")
            .ShouldBe("0.01");
        (await client.CreateOkAsync(owner, "2026-12-01", category, "999.999.999.999,99"))
            .Str("amount")
            .ShouldBe("999999999999.99");
        (await client.CreateOkAsync(owner, "2026-12-01", category, "12.500,50"))
            .Str("amount")
            .ShouldBe("12500.50");
        (await client.CreateOkAsync(owner, "2026-12-01", category, "12500,5"))
            .Str("amount")
            .ShouldBe("12500.50");
        (await client.CreateOkAsync(owner, "2026-12-01", category, "1", new string('a', 200)))
            .Str("description")
            .Length.ShouldBe(200);

        using var tooLong = await client.CreateAsync(
            owner,
            ExpenseRequests.Body("2026-12-01", category, "1", new string('a', 201))
        );
        var problem = await tooLong.ShouldBeProblemAsync(
            HttpStatusCode.BadRequest,
            "request.validation_failed"
        );
        problem
            .GetProperty("errors")
            .GetProperty("description")[0]
            .GetString()
            .ShouldBe("Açıklama en fazla 200 karakter olabilir.");
        (await factory.ExpenseCountAsync(tenant)).ShouldBe(5);

        // Başka kurumun kategorisi 404.
        var (_, other) = await client.ExpenseTenantAsync(factory, "Gider Başka Kategori");
        using var foreign = await client.CreateAsync(
            other,
            ExpenseRequests.Body("2026-12-01", category, "1")
        );
        await foreign.ShouldBeProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
    }

    [Fact]
    public async Task UpdateExpense_MovesToOtherMonth()
    {
        using var client = factory.CreateClient();
        var (_, owner) = await client.ExpenseTenantAsync(factory, "Gider Taşı");
        var categories = await client.CategoryIdsAsync(owner);
        var created = await client.CreateOkAsync(
            owner,
            "2026-12-05",
            categories["Personel"],
            "92.000",
            "Saha"
        );

        using var response = await client.UpdateAsync(
            owner,
            created.Id(),
            "2027-01-10",
            categories["Taşeron / dış hizmet"],
            "95.000,40",
            "Saha montaj ekibi",
            created.Ver()
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var updated = await response.ReadElementAsync();
        (updated.Str("period"), updated.Str("categoryName"), updated.Str("amount")).ShouldBe(
            ("2027-01", "Taşeron / dış hizmet", "95000.40")
        );

        (await client.MonthOkAsync(owner, December)).Rows().ShouldBeEmpty();
        (await client.MonthOkAsync(owner, "2027-01"))
            .Rows()
            .ShouldBe([("2027-01-10", "Taşeron / dış hizmet", "95000", "Saha montaj ekibi")]);
    }

    [Fact]
    public async Task DeleteExpense_RemovesAndUpdatesTotals()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.ExpenseTenantAsync(factory, "Gider Sil");
        var categories = await client.CategoryIdsAsync(owner);
        var keep = await client.CreateOkAsync(
            owner,
            "2026-12-01",
            categories["Pazarlama"],
            "30.000"
        );
        var remove = await client.CreateOkAsync(
            owner,
            "2026-12-02",
            categories["Pazarlama"],
            "10.000"
        );

        using (var stale = await client.DeleteAsync(owner, remove.Id(), remove.Ver() + 1))
        {
            await stale.ShouldBeProblemAsync(
                HttpStatusCode.Conflict,
                "expense.concurrency_conflict"
            );
        }

        using var deleted = await client.DeleteAsync(owner, remove.Id(), remove.Ver());
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var month = await client.MonthOkAsync(owner, December);
        month.Items("expenses").Select(e => e.Id()).ShouldBe([keep.Id()]);
        month.Str("totalWhole").ShouldBe("30000");
        (await factory.ExpenseEventsAsync(tenant))
            .Select(e => e.Type)
            .ShouldBe([
                EventLogType.ExpenseAdded,
                EventLogType.ExpenseAdded,
                EventLogType.ExpenseDeleted,
            ]);

        using var again = await client.DeleteAsync(owner, remove.Id(), remove.Ver());
        await again.ShouldBeProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
    }

    [Fact]
    public async Task ExpenseMonth_CategorySummaryRoundedAndSorted()
    {
        using var client = factory.CreateClient();
        var (_, owner) = await client.ExpenseTenantAsync(factory, "Gider Özet");
        var c = await client.CategoryIdsAsync(owner);
        await client.CreateOkAsync(owner, "2026-12-01", c["Ofis ve operasyon"], "46.000");
        await client.CreateOkAsync(owner, "2026-12-03", c["Personel"], "310.000");
        await client.CreateOkAsync(owner, "2026-12-05", c["Taşeron / dış hizmet"], "92.000");
        await client.CreateOkAsync(owner, "2026-12-08", c["Pazarlama"], "29.999,50");
        await client.CreateOkAsync(owner, "2026-12-09", c["Pazarlama"], "0,50");

        var month = await client.MonthOkAsync(owner, December);
        (month.Str("total"), month.Str("totalWhole")).ShouldBe(("478000.00", "478000"));
        month
            .Items("byCategory")
            .Select(x =>
                (
                    x.Str("categoryName"),
                    x.Str("amount"),
                    x.Str("amountWhole"),
                    x.GetProperty("sharePercent").GetInt32()
                )
            )
            .ShouldBe([
                ("Personel", "310000.00", "310000", 64),
                ("Taşeron / dış hizmet", "92000.00", "92000", 19),
                ("Ofis ve operasyon", "46000.00", "46000", 9),
                ("Pazarlama", "30000.00", "30000", 6),
            ]);
        // Kuruşlu tutar listede kuruşsuz: 29.999,50 → 30.000; 0,50 → 1.
        month.Rows().Select(r => r.Whole).ShouldBe(["46000", "310000", "92000", "30000", "1"]);

        // Gideri olmayan ay: boş özet, toplam 0.
        var empty = await client.MonthOkAsync(owner, "2026-11");
        empty.Items("byCategory").ShouldBeEmpty();
        empty.Str("totalWhole").ShouldBe("0");
    }

    [Fact]
    public async Task ExpenseMonth_OutOfRange_NotFound()
    {
        using var client = factory.CreateClient();
        var (_, owner) = await client.ExpenseTenantAsync(factory, "Gider Aralık");
        foreach (var period in new[] { "2024-12", "2028-01", "2026-13", "kasım" })
        {
            using var response = await client.MonthAsync(owner, period);
            await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        }

        (await client.MonthOkAsync(owner, "2025-01")).Str("period").ShouldBe("2025-01");
        (await client.MonthOkAsync(owner, "2027-12")).Str("period").ShouldBe("2027-12");
    }

    [Fact]
    public async Task NewOrganization_HasDefaultCategories()
    {
        using var client = factory.CreateClient();
        var (_, owner) = await client.ExpenseTenantAsync(factory, "Varsayılan Kategori");
        (await client.CategoriesOkAsync(owner))
            .EnumerateArray()
            .Select(c => (c.Str("name"), c.GetProperty("expenseCount").GetInt32()))
            .ShouldBe([
                ("Personel", 0),
                ("Taşeron / dış hizmet", 0),
                ("Ofis ve operasyon", 0),
                ("Pazarlama", 0),
            ]);
        (await client.MonthOkAsync(owner, December))
            .Items("categories")
            .Select(c => c.Str("name"))
            .ShouldBe(ExpenseCategory.Defaults);
    }

    [Fact]
    public async Task ExpenseCategories_AddRenameDuplicateDelete()
    {
        using var client = factory.CreateClient();
        var (_, owner) = await client.ExpenseTenantAsync(factory, "Kategori Yönetimi");

        using var created = await client.CreateCategoryAsync(owner, "  Seyahat  ");
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var travel = await created.ReadElementAsync();
        travel.Str("name").ShouldBe("Seyahat");

        foreach (var duplicate in new[] { "seyahat", "SEYAHAT", "personel", "PERSONEL" })
        {
            using var response = await client.CreateCategoryAsync(owner, duplicate);
            await response.ShouldBeProblemAsync(
                HttpStatusCode.Conflict,
                "expense_category.duplicate_name"
            );
        }

        using (var istanbul = await client.CreateCategoryAsync(owner, "istanbul ofisi"))
        {
            istanbul.StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        using (var dotted = await client.CreateCategoryAsync(owner, "İSTANBUL OFİSİ"))
        {
            await dotted.ShouldBeProblemAsync(
                HttpStatusCode.Conflict,
                "expense_category.duplicate_name"
            );
        }

        foreach (var invalid in new[] { "", "   ", new string('a', 61) })
        {
            using var response = await client.CreateCategoryAsync(owner, invalid);
            await response.ShouldBeProblemAsync(
                HttpStatusCode.BadRequest,
                "request.validation_failed"
            );
        }

        using (
            var renamed = await client.RenameCategoryAsync(
                owner,
                travel.Id(),
                "Seyahat ve konaklama"
            )
        )
        {
            renamed.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        // Yeniden adlandırma geçmiş giderde görünür; kullanılan kategori silinemez.
        await client.CreateOkAsync(owner, "2026-11-20", travel.Id(), "5.000");
        (await client.MonthOkAsync(owner, "2026-11"))
            .Rows()[0]
            .Category.ShouldBe("Seyahat ve konaklama");
        using (var inUse = await client.DeleteCategoryAsync(owner, travel.Id()))
        {
            await inUse.ShouldBeProblemAsync(HttpStatusCode.Conflict, "expense_category.in_use");
        }

        var unused = await client.CreateCategoryAsync(owner, "Eğitim");
        var training = await unused.ReadElementAsync();
        using (var deleted = await client.DeleteCategoryAsync(owner, training.Id()))
        {
            deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        (await client.CategoryIdsAsync(owner)).Keys.ShouldNotContain("Eğitim");
    }

    [Fact]
    public async Task Recurrence_SuggestsNextMonthsNotFuture()
    {
        using var client = factory.CreateClient();
        var (_, owner) = await client.ExpenseTenantAsync(factory, "Tekrar Öneri");
        var office = (await client.CategoryIdsAsync(owner))["Ofis ve operasyon"];
        var first = await client.CreateOkAsync(
            owner,
            "2026-01-31",
            office,
            "46.000",
            "Ofis kirası",
            repeat: true,
            endPeriod: "2026-03"
        );
        var ruleId = first.GetProperty("recurrenceId").GetGuid();

        var january = await client.MonthOkAsync(owner, "2026-01");
        january.Items("suggestions").ShouldBeEmpty();
        january.Rows().ShouldBe([("2026-01-31", "Ofis ve operasyon", "46000", "Ofis kirası")]);

        var february = await client.MonthOkAsync(owner, "2026-02");
        var suggestion = february.Items("suggestions").ShouldHaveSingleItem();
        (
            suggestion.Str("date"),
            suggestion.Str("amountWhole"),
            suggestion.GetProperty("recurrenceId").GetGuid()
        ).ShouldBe(("2026-02-28", "46000", ruleId));
        february.Items("expenses").ShouldBeEmpty();
        february.Str("totalWhole").ShouldBe("0");

        (await client.MonthOkAsync(owner, "2026-03"))
            .Items("suggestions")
            .Single()
            .Str("date")
            .ShouldBe("2026-03-31");
        (await client.MonthOkAsync(owner, "2026-04")).Items("suggestions").ShouldBeEmpty();

        // Bitişsiz kural: bu ay öneri var, gelecek ay yok.
        var open = await client.CreateOkAsync(
            owner,
            "2026-11-15",
            office,
            "4.500",
            "Yazılım",
            repeat: true
        );
        (await client.MonthOkAsync(owner, December))
            .Items("suggestions")
            .Single()
            .Str("date")
            .ShouldBe("2026-12-15");
        (await client.MonthOkAsync(owner, "2027-01")).Items("suggestions").ShouldBeEmpty();
        using var future = await client.ConfirmAsync(
            owner,
            open.GetProperty("recurrenceId").GetGuid(),
            "2027-01"
        );
        await future.ShouldBeProblemAsync(HttpStatusCode.NotFound, "resource.not_found");

        // Bitiş ayı başlangıçtan önce ya da gelecek yılın sonundan sonra olamaz.
        foreach (
            var (end, message) in new[]
            {
                ("2026-10", "Bitiş ayı başlangıçtan önce olamaz."),
                ("2028-01", "Bitiş ayı en geç gelecek yılın Aralık ayı olabilir."),
            }
        )
        {
            using var response = await client.CreateAsync(
                owner,
                ExpenseRequests.Body("2026-11-15", office, "1", repeat: true, endPeriod: end)
            );
            var problem = await response.ShouldBeProblemAsync(
                HttpStatusCode.BadRequest,
                "request.validation_failed"
            );
            problem.GetProperty("errors").GetProperty("endPeriod")[0].GetString().ShouldBe(message);
        }
    }

    [Fact]
    public async Task ConfirmSuggestion_AddsRecurringExpense()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.ExpenseTenantAsync(factory, "Öneri Onay");
        var office = (await client.CategoryIdsAsync(owner))["Ofis ve operasyon"];
        var first = await client.CreateOkAsync(
            owner,
            "2026-11-01",
            office,
            "46.000",
            "Ofis kirası",
            repeat: true
        );
        var ruleId = first.GetProperty("recurrenceId").GetGuid();

        using var confirmed = await client.ConfirmAsync(owner, ruleId, December);
        confirmed.StatusCode.ShouldBe(
            HttpStatusCode.Created,
            await confirmed.Content.ReadAsStringAsync()
        );
        var expense = await confirmed.ReadElementAsync();
        (
            expense.Str("date"),
            expense.Str("amount"),
            expense.Str("description"),
            expense.GetProperty("recurrenceId").GetGuid()
        ).ShouldBe(("2026-12-01", "46000.00", "Ofis kirası", ruleId));

        var month = await client.MonthOkAsync(owner, December);
        month.Items("suggestions").ShouldBeEmpty();
        month.Str("totalWhole").ShouldBe("46000");

        using var twice = await client.ConfirmAsync(owner, ruleId, December);
        await twice.ShouldBeProblemAsync(
            HttpStatusCode.Conflict,
            "expense.suggestion_already_confirmed"
        );
        (await factory.ExpenseEventsAsync(tenant))
            .Select(e => e.Type)
            .ShouldBe([
                EventLogType.ExpenseRecurrenceAdded,
                EventLogType.ExpenseAdded,
                EventLogType.ExpenseAdded,
            ]);
    }

    [Fact]
    public async Task SkipSuggestion_NotSuggestedAgain()
    {
        using var client = factory.CreateClient();
        var (_, owner) = await client.ExpenseTenantAsync(factory, "Öneri Atla");
        var office = (await client.CategoryIdsAsync(owner))["Ofis ve operasyon"];
        var ruleId = (
            await client.CreateOkAsync(owner, "2026-11-01", office, "46.000", null, repeat: true)
        )
            .GetProperty("recurrenceId")
            .GetGuid();

        using var skipped = await client.SkipAsync(owner, ruleId, December);
        skipped.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await client.MonthOkAsync(owner, December)).Items("suggestions").ShouldBeEmpty();

        using var again = await client.SkipAsync(owner, ruleId, December);
        await again.ShouldBeProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        using var confirm = await client.ConfirmAsync(owner, ruleId, December);
        await confirm.ShouldBeProblemAsync(HttpStatusCode.NotFound, "resource.not_found");

        // Atlanan aya elle gider eklenebilir.
        await client.CreateOkAsync(owner, "2026-12-01", office, "46.000");
        (await client.MonthOkAsync(owner, December)).Items("expenses").Count().ShouldBe(1);
    }

    [Fact]
    public async Task DeleteRecurringExpense_SuggestionReturns()
    {
        using var client = factory.CreateClient();
        var (_, owner) = await client.ExpenseTenantAsync(factory, "Kural Gideri Sil");
        var office = (await client.CategoryIdsAsync(owner))["Ofis ve operasyon"];
        var first = await client.CreateOkAsync(
            owner,
            "2026-12-01",
            office,
            "46.000",
            null,
            repeat: true
        );
        (await client.MonthOkAsync(owner, December)).Items("suggestions").ShouldBeEmpty();

        using var deleted = await client.DeleteAsync(owner, first.Id(), first.Ver());
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await client.MonthOkAsync(owner, December))
            .Items("suggestions")
            .Single()
            .GetProperty("recurrenceId")
            .GetGuid()
            .ShouldBe(first.GetProperty("recurrenceId").GetGuid());
    }

    /// <summary>Review round 1 L-5: taşıma çakışması kendi mesajıyla; eşzamanlı atlamalar 500/409 vermez, tek atlama kalır.</summary>
    [Fact]
    public async Task RecurringExpense_MovedToTakenMonth_And_ConcurrentSkips()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.ExpenseTenantAsync(factory, "Kural Taşı Atla");
        var office = (await client.CategoryIdsAsync(owner))["Ofis ve operasyon"];
        var first = await client.CreateOkAsync(
            owner,
            "2026-10-01",
            office,
            "46.000",
            null,
            repeat: true
        );
        var ruleId = first.GetProperty("recurrenceId").GetGuid();
        using (var november = await client.ConfirmAsync(owner, ruleId, "2026-11"))
        {
            november.StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        using (
            var moved = await client.UpdateAsync(
                owner,
                first.Id(),
                "2026-11-02",
                office,
                "46.000",
                null,
                first.Ver()
            )
        )
        {
            var problem = await moved.ShouldBeProblemAsync(
                HttpStatusCode.Conflict,
                "expense.recurrence_period_taken"
            );
            problem
                .Str("title")
                .ShouldBe("Bu tekrarın o ayda zaten gideri var. Değişiklik kaydedilmedi.");
        }

        var skips = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => client.SkipAsync(owner, ruleId, December))
        );
        try
        {
            skips.ShouldAllBe(r =>
                r.StatusCode == HttpStatusCode.NoContent || r.StatusCode == HttpStatusCode.NotFound
            );
            skips.Count(r => r.StatusCode == HttpStatusCode.NoContent).ShouldBeGreaterThan(0);
        }
        finally
        {
            foreach (var response in skips)
            {
                response.Dispose();
            }
        }

        var skipped = 0;
        await factory.WithTenantDbAsync(tenant, async db =>
            skipped = await db.ExpenseRecurrenceSkips.CountAsync()
        );
        skipped.ShouldBe(1);
        (await client.MonthOkAsync(owner, December)).Items("suggestions").ShouldBeEmpty();
    }

    /// <summary>Review round 1 L-6: sürümsüz silme 400 (alan hatası), gider değişmez.</summary>
    [Fact]
    public async Task DeleteExpense_WithoutVersion_BadRequest()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.ExpenseTenantAsync(factory, "Sürümsüz Sil");
        var category = (await client.CategoryIdsAsync(owner))["Pazarlama"];
        var created = await client.CreateOkAsync(owner, "2026-12-01", category, "1.000");
        using var response = await client.SendAsync(
            HttpMethod.Delete,
            $"{ExpenseRequests.BasePath}/{created.Id()}",
            owner
        );
        var problem = await response.ShouldBeProblemAsync(
            HttpStatusCode.BadRequest,
            "request.validation_failed"
        );
        problem
            .GetProperty("errors")
            .GetProperty("version")[0]
            .GetString()
            .ShouldBe("Sürüm gerekli.");
        (await factory.ExpenseCountAsync(tenant)).ShouldBe(1);
    }

    [Fact]
    public async Task ConfirmSuggestion_Concurrent_SingleExpense()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.ExpenseTenantAsync(factory, "Eşzamanlı Onay");
        var office = (await client.CategoryIdsAsync(owner))["Ofis ve operasyon"];
        var ruleId = (
            await client.CreateOkAsync(owner, "2026-10-01", office, "46.000", null, repeat: true)
        )
            .GetProperty("recurrenceId")
            .GetGuid();
        var countBefore = await factory.ExpenseCountAsync(tenant);

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => client.ConfirmAsync(owner, ruleId, December))
        );
        try
        {
            responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
            responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(3);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }

        (await factory.ExpenseCountAsync(tenant)).ShouldBe(countBefore + 1);
    }

    [Fact]
    public async Task UpdateRecurrence_AffectsOnlyUnconfirmed()
    {
        using var client = factory.CreateClient();
        var (_, owner) = await client.ExpenseTenantAsync(factory, "Tekrar Düzenle");
        var c = await client.CategoryIdsAsync(owner);
        var first = await client.CreateOkAsync(
            owner,
            "2026-10-01",
            c["Ofis ve operasyon"],
            "46.000",
            "Kira",
            repeat: true
        );
        var ruleId = first.GetProperty("recurrenceId").GetGuid();
        using (var november = await client.ConfirmAsync(owner, ruleId, "2026-11"))
        {
            november.StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        using var rule = await client.RecurrenceAsync(owner, ruleId);
        var body = await rule.ReadElementAsync();
        (body.Str("startPeriod"), body.GetProperty("dayOfMonth").GetInt32()).ShouldBe(
            ("2026-10", 1)
        );

        using var updated = await client.UpdateRecurrenceAsync(
            owner,
            ruleId,
            c["Personel"],
            "48.000",
            "Kira (zamlı)",
            null,
            body.Ver()
        );
        updated.StatusCode.ShouldBe(HttpStatusCode.OK, await updated.Content.ReadAsStringAsync());

        using (
            var stale = await client.UpdateRecurrenceAsync(
                owner,
                ruleId,
                c["Personel"],
                "49.000",
                null,
                null,
                body.Ver()
            )
        )
        {
            await stale.ShouldBeProblemAsync(
                HttpStatusCode.Conflict,
                "expense.concurrency_conflict"
            );
        }

        // Onaylanmış Ekim ve Kasım giderleri değişmez; Aralık önerisi yeni değerlerle.
        (await client.MonthOkAsync(owner, "2026-10"))
            .Rows()
            .ShouldBe([("2026-10-01", "Ofis ve operasyon", "46000", "Kira")]);
        (await client.MonthOkAsync(owner, "2026-11"))
            .Rows()
            .ShouldBe([("2026-11-01", "Ofis ve operasyon", "46000", "Kira")]);
        var suggestion = (await client.MonthOkAsync(owner, December)).Items("suggestions").Single();
        (
            suggestion.Str("categoryName"),
            suggestion.Str("amountWhole"),
            suggestion.Str("description")
        ).ShouldBe(("Personel", "48000", "Kira (zamlı)"));
    }

    [Fact]
    public async Task EndRecurrence_StopsLaterSuggestions()
    {
        using var client = factory.CreateClient();
        var (_, owner) = await client.ExpenseTenantAsync(factory, "Tekrar Bitir");
        var office = (await client.CategoryIdsAsync(owner))["Ofis ve operasyon"];
        var ruleId = (
            await client.CreateOkAsync(owner, "2026-09-01", office, "46.000", null, repeat: true)
        )
            .GetProperty("recurrenceId")
            .GetGuid();
        using var rule = await client.RecurrenceAsync(owner, ruleId);
        var version = (await rule.ReadElementAsync()).Ver();

        using var ended = await client.EndRecurrenceAsync(owner, ruleId, "2026-10", version);
        ended.StatusCode.ShouldBe(HttpStatusCode.OK, await ended.Content.ReadAsStringAsync());
        (await ended.ReadElementAsync()).Str("endPeriod").ShouldBe("2026-10");

        (await client.MonthOkAsync(owner, "2026-10")).Items("suggestions").ShouldHaveSingleItem();
        (await client.MonthOkAsync(owner, "2026-11")).Items("suggestions").ShouldBeEmpty();
        (await client.MonthOkAsync(owner, December)).Items("suggestions").ShouldBeEmpty();

        using var tooEarly = await client.EndRecurrenceAsync(
            owner,
            ruleId,
            "2026-08",
            (await (await client.RecurrenceAsync(owner, ruleId)).ReadElementAsync()).Ver()
        );
        var problem = await tooEarly.ShouldBeProblemAsync(
            HttpStatusCode.BadRequest,
            "request.validation_failed"
        );
        problem
            .GetProperty("errors")
            .GetProperty("period")[0]
            .GetString()
            .ShouldBe("Bitiş ayı başlangıçtan önce olamaz.");
    }

    [Fact]
    public async Task PastMonthExpenseChanges_FlaggedInEventLog()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.ExpenseTenantAsync(factory, "Gider Geçmiş Ay");
        var c = await client.CategoryIdsAsync(owner);

        var november = await client.CreateOkAsync(owner, "2026-11-27", c["Pazarlama"], "7.800");
        november.GetProperty("pastPeriod").GetBoolean().ShouldBeTrue();
        var december = await client.CreateOkAsync(owner, "2026-12-02", c["Pazarlama"], "1.000");
        using (
            var changed = await client.UpdateAsync(
                owner,
                november.Id(),
                "2026-11-28",
                c["Pazarlama"],
                "8.000",
                null,
                november.Ver()
            )
        )
        {
            changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using (
            var moved = await client.UpdateAsync(
                owner,
                december.Id(),
                "2026-11-30",
                c["Pazarlama"],
                "1.000",
                null,
                december.Ver()
            )
        )
        {
            moved.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var ruleId = (
            await client.CreateOkAsync(
                owner,
                "2026-10-05",
                c["Ofis ve operasyon"],
                "100",
                null,
                repeat: true
            )
        )
            .GetProperty("recurrenceId")
            .GetGuid();
        using (var confirmNovember = await client.ConfirmAsync(owner, ruleId, "2026-11"))
        {
            confirmNovember.StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        using (var confirmDecember = await client.ConfirmAsync(owner, ruleId, December))
        {
            confirmDecember.StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        var current = await client.MonthOkAsync(owner, "2026-11");
        var toDelete = current.Items("expenses").First(e => e.Str("date") == "2026-11-28");
        using (var deleted = await client.DeleteAsync(owner, toDelete.Id(), toDelete.Ver()))
        {
            deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        (await factory.ExpenseEventsAsync(tenant))
            .Where(e => e.EntityType == EventLogEntry.ExpenseEntityType)
            .Select(e => (e.Type, e.Date, e.PreviousDate, e.PastMonthCorrection))
            .ShouldBe([
                (
                    EventLogType.ExpenseAdded,
                    new DateOnly(2026, 11, 27),
                    (DateOnly?)null,
                    (bool?)true
                ),
                (EventLogType.ExpenseAdded, new DateOnly(2026, 12, 2), null, false),
                (
                    EventLogType.ExpenseChanged,
                    new DateOnly(2026, 11, 28),
                    new DateOnly(2026, 11, 27),
                    true
                ),
                (
                    EventLogType.ExpenseChanged,
                    new DateOnly(2026, 11, 30),
                    new DateOnly(2026, 12, 2),
                    true
                ),
                (EventLogType.ExpenseAdded, new DateOnly(2026, 10, 5), null, true),
                (EventLogType.ExpenseAdded, new DateOnly(2026, 11, 5), null, true),
                (EventLogType.ExpenseAdded, new DateOnly(2026, 12, 5), null, false),
                (EventLogType.ExpenseDeleted, new DateOnly(2026, 11, 28), null, true),
            ]);
    }

    /// <summary>VERIFY F-5: eski tarih geçmiş ayda, yeni tarih bu ayda olan değişiklik de geçmiş ay düzeltmesidir.</summary>
    [Fact]
    public async Task UpdateExpense_FromPastMonthToCurrent_Flagged()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.ExpenseTenantAsync(factory, "Gider Geçmişten Bu Aya");
        var category = (await client.CategoryIdsAsync(owner))["Pazarlama"];
        var november = await client.CreateOkAsync(owner, "2026-11-27", category, "7.800");

        using var moved = await client.UpdateAsync(
            owner,
            november.Id(),
            "2026-12-02",
            category,
            "7.800",
            null,
            november.Ver()
        );
        moved.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await moved.ReadElementAsync()).GetProperty("pastPeriod").GetBoolean().ShouldBeFalse();

        var changed = (await factory.ExpenseEventsAsync(tenant)).Single(e =>
            e.Type == EventLogType.ExpenseChanged
        );
        (changed.PreviousDate, changed.Date, changed.PastMonthCorrection).ShouldBe(
            (new DateOnly(2026, 11, 27), new DateOnly(2026, 12, 2), (bool?)true)
        );
    }

    [Fact]
    public async Task PastMonth_IstanbulBoundary()
    {
        using var setup = factory.CreateClient();
        var (tenant, _) = await setup.ExpenseTenantAsync(factory, "Gider Ay Sınırı");

        // 30 Kasım 21:30Z = 1 Aralık 00:30 İstanbul: Kasım geçmiş ay.
        await using var december = factory.AtInstant(
            new DateTimeOffset(2026, 11, 30, 21, 30, 0, TimeSpan.Zero)
        );
        using var client = december.CreateClient();
        var owner = await client.TokenForAsync(factory, tenant);
        var category = (await client.CategoryIdsAsync(owner))["Pazarlama"];
        (await client.CreateOkAsync(owner, "2026-11-30", category, "1"))
            .GetProperty("pastPeriod")
            .GetBoolean()
            .ShouldBeTrue();

        // 30 Kasım 20:30Z = 23:30 İstanbul: hâlâ Kasım.
        await using var november = factory.AtInstant(
            new DateTimeOffset(2026, 11, 30, 20, 30, 0, TimeSpan.Zero)
        );
        using var earlier = november.CreateClient();
        var session = await earlier.TokenForAsync(factory, tenant);
        (await earlier.CreateOkAsync(session, "2026-11-30", category, "1"))
            .GetProperty("pastPeriod")
            .GetBoolean()
            .ShouldBeFalse();
        (await earlier.MonthOkAsync(session)).Str("period").ShouldBe("2026-11");
    }

    [Fact]
    public async Task ExpenseFlow_DescriptionNeverInEventLogOrLogs()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.ExpenseTenantAsync(factory, "Gider KVKK");
        var category = (await client.CategoryIdsAsync(owner))["Personel"];
        var marker = CustomerRequests.NewToken();
        var secret = $"Gizli Kişi {marker} maaşı";

        var created = await client.CreateOkAsync(
            owner,
            "2026-11-03",
            category,
            "50.000",
            secret,
            repeat: true
        );
        using (
            var updated = await client.UpdateAsync(
                owner,
                created.Id(),
                "2026-11-04",
                category,
                "51.000",
                secret + " (düzeltme)",
                created.Ver()
            )
        )
        {
            updated.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using (
            var invalid = await client.CreateAsync(
                owner,
                ExpenseRequests.Body("2026-11-03", category, "0", secret)
            )
        )
        {
            invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        var events = await factory.ExpenseEventsAsync(tenant);
        events.ShouldNotBeEmpty();
        foreach (var entry in events)
        {
            typeof(EventLogEntry)
                .GetProperties()
                .Where(p => p.PropertyType == typeof(string))
                .Select(p => (string?)p.GetValue(entry))
                .ShouldAllBe(v => v == null || !v.Contains(marker));
        }

        // Her düzeydeki (Trace dahil) log satırında bu akışın açıklaması yok.
        factory.CapturedLogs.ShouldAllBe(line => !line.Contains(marker));
    }

    [Fact]
    public async Task UpdateExpense_Concurrent_OneConflict()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.ExpenseTenantAsync(factory, "Gider Eşzamanlı");
        var category = (await client.CategoryIdsAsync(owner))["Pazarlama"];
        var created = await client.CreateOkAsync(owner, "2026-12-01", category, "1.000");

        var responses = await Task.WhenAll(
            client.UpdateAsync(
                owner,
                created.Id(),
                "2026-12-01",
                category,
                "2.000",
                null,
                created.Ver()
            ),
            client.UpdateAsync(
                owner,
                created.Id(),
                "2026-12-01",
                category,
                "3.000",
                null,
                created.Ver()
            )
        );
        try
        {
            responses
                .Select(r => r.StatusCode)
                .Order()
                .ShouldBe([HttpStatusCode.OK, HttpStatusCode.Conflict]);
            var conflict = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
            (await conflict.ReadElementAsync())
                .Str("title")
                .ShouldBe("Bu gider siz düzenlerken değişti. Değişiklik kaydedilmedi.");
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }

        (await factory.ExpenseEventsAsync(tenant))
            .Count(e => e.Type == EventLogType.ExpenseChanged)
            .ShouldBe(1);
    }

    [Fact]
    public async Task ExpenseMonth_500Expenses50Rules_Under2Seconds()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.ExpenseTenantAsync(factory, "Gider Hacim");
        var category = (await client.CategoryIdsAsync(owner))["Ofis ve operasyon"];
        var now = factory.Clock.GetUtcNow();
        await factory.WithTenantDbAsync(tenant, async db =>
        {
            for (var i = 0; i < 50; i++)
            {
                db.ExpenseRecurrences.Add(
                    ExpenseRecurrence.Create(
                        tenant.OrganizationId,
                        new DateOnly(2026, 1, 1 + (i % 28)),
                        category,
                        100m + i,
                        $"Kural {i}",
                        null,
                        now
                    )
                );
            }

            for (var i = 0; i < 500; i++)
            {
                db.Expenses.Add(
                    Expense.Create(
                        tenant.OrganizationId,
                        new DateOnly(2026, 12, 1 + (i % 28)),
                        category,
                        10m + i,
                        $"Gider {i}",
                        null,
                        now
                    )
                );
            }

            await db.SaveChangesAsync();
        });

        await client.MonthOkAsync(owner, December);
        var watch = Stopwatch.StartNew();
        var month = await client.MonthOkAsync(owner, December);
        watch.Stop();
        month.Items("expenses").Count().ShouldBe(500);
        month.Items("suggestions").Count().ShouldBe(50);
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(2));
    }
}
