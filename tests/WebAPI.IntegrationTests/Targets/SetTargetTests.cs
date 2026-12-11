using System.Net;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;

namespace CompanyScorecard.WebAPI.IntegrationTests.Targets;

/// <summary>
/// Spec 0015 — AC-1 (koy, değiştir, kaldır; aynı değer değişiklik değil), AC-2 (roll-up hesaplanır,
/// saklanmaz), AC-3 (elle çeyrek hedefi ve fark), AC-4 (değer sınırları; reddedilen istek hiçbir şey
/// yazmaz), AC-5 (tarihçe ve olay; geçmiş ay İstanbul saatiyle), AC-7 (yıl seçici, yılbaşı İstanbul
/// saatiyle; aralık dışı yıl 404). Uygulamanın saati 2026-12-06 (İstanbul): bu yıl 2026, bu ay Aralık.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class SetTargetTests(ApiFactory factory)
{
    private const int Year = 2026;

    [Fact]
    public async Task SetTarget_Month_SetChangeRemove()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.TargetTenantAsync(factory, "Ay Hedefi");
        var empty = await client.TargetYearOkAsync(owner);
        empty.GetProperty("year").GetInt32().ShouldBe(Year);
        empty.GetProperty("hasAnyTarget").GetBoolean().ShouldBeFalse();
        empty.Month(12).Optional("target").ShouldBeNull();
        empty.Month(12).OptionalVersion().ShouldBeNull();

        // Koy: boş aya ₺450.000 (bin ayraçlı); tablo ve toplamlar hemen günceller.
        using (
            var first = await client.SetTargetAsync(
                owner,
                Year,
                TargetScope.Month,
                12,
                "450.000",
                null
            )
        )
        {
            first.StatusCode.ShouldBe(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
            var detail = await first.ReadElementAsync();
            detail.Text("target").ShouldBe("450000");
            detail.Text("scope").ShouldBe("month");
            detail.GetProperty("index").GetInt32().ShouldBe(12);
            detail.HistoryRows().ShouldBe([("set", null, "450000", false)]);
        }

        var set = await client.TargetYearOkAsync(owner, Year);
        set.GetProperty("hasAnyTarget").GetBoolean().ShouldBeTrue();
        set.Month(12).Text("target").ShouldBe("450000");
        set.Quarter(4).Text("target").ShouldBe("450000");
        set.YearTotal().Text("target").ShouldBe("450000");
        var version = set.Month(12).OptionalVersion();
        version.ShouldNotBeNull();

        // Aynı değer (bin ayraçsız yazılmış) değişiklik değildir: tarihçe ve olay eklenmez, sürüm aynı.
        using (
            var same = await client.SetTargetAsync(
                owner,
                Year,
                TargetScope.Month,
                12,
                "450000",
                version
            )
        )
        {
            same.StatusCode.ShouldBe(HttpStatusCode.OK, await same.Content.ReadAsStringAsync());
            var detail = await same.ReadElementAsync();
            detail.HistoryRows().ShouldBe([("set", null, "450000", false)]);
            detail.OptionalVersion().ShouldBe(version);
        }

        (await factory.TargetChangesAsync(tenant)).Count.ShouldBe(1);
        (await factory.TargetEventsAsync(tenant)).Count.ShouldBe(1);

        // Değiştir.
        var changed = await client.SetTargetOkAsync(owner, Year, TargetScope.Month, 12, "400.000");
        changed.Text("target").ShouldBe("400000");
        changed
            .HistoryRows()
            .ShouldBe([("set", null, "450000", false), ("changed", "450000", "400000", false)]);
        var afterChange = await client.TargetYearOkAsync(owner, Year);
        afterChange.Month(12).Text("target").ShouldBe("400000");
        afterChange.Quarter(4).Text("target").ShouldBe("400000");
        afterChange.YearTotal().Text("target").ShouldBe("400000");

        // Kaldır: onay yok; tarihçeye yazılır; tablo "—".
        var removed = await client.RemoveTargetOkAsync(owner, Year, TargetScope.Month, 12);
        removed.Optional("target").ShouldBeNull();
        removed
            .HistoryRows()
            .ShouldBe([
                ("set", null, "450000", false),
                ("changed", "450000", "400000", false),
                ("removed", "400000", null, false),
            ]);
        var afterRemove = await client.TargetYearOkAsync(owner, Year);
        afterRemove.GetProperty("hasAnyTarget").GetBoolean().ShouldBeFalse();
        afterRemove.Month(12).Optional("target").ShouldBeNull();
        afterRemove.Quarter(4).Optional("target").ShouldBeNull();
        afterRemove.YearTotal().Optional("target").ShouldBeNull();

        // Kaldırılmış hedef yeniden kaldırılamaz (404); yeniden konabilir. Sınırlar kabul (AC-4).
        using (
            var again = await client.RemoveTargetAsync(
                owner,
                Year,
                TargetScope.Month,
                12,
                removed.Version()
            )
        )
        {
            await again.ShouldBeProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        }

        (await client.SetTargetOkAsync(owner, Year, TargetScope.Month, 12, "1"))
            .Text("target")
            .ShouldBe("1");
        var max = await client.SetTargetOkAsync(
            owner,
            Year,
            TargetScope.Month,
            12,
            "999.999.999.999"
        );
        max.Text("target").ShouldBe("999999999999");
        max.HistoryRows()
            .Skip(3)
            .ShouldBe([("set", null, "1", false), ("changed", "1", "999999999999", false)]);
        (await client.TargetYearOkAsync(owner, Year))
            .YearTotal()
            .Text("target")
            .ShouldBe("999999999999");

        // Hiç konmamış ayın hedefi kaldırılamaz.
        using var never = await client.RemoveTargetAsync(owner, Year, TargetScope.Month, 6, 1);
        await never.ShouldBeProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        (await factory.TargetChangesAsync(tenant)).Count.ShouldBe(5);
        (await factory.TargetEventsAsync(tenant)).Count.ShouldBe(5);
    }

    [Fact]
    public async Task GetTargetYear_RollupNotStored()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.TargetTenantAsync(factory, "Roll-up");
        var empty = await client.TargetYearOkAsync(owner, Year);
        foreach (var quarter in empty.GetProperty("quarters").EnumerateArray())
        {
            quarter.Optional("target").ShouldBeNull();
            quarter.Optional("monthsTotal").ShouldBeNull();
        }

        empty.YearTotal().Optional("target").ShouldBeNull();

        await client.SetTargetOkAsync(owner, Year, TargetScope.Month, 1, "100.000");
        await client.SetTargetOkAsync(owner, Year, TargetScope.Month, 2, "200.000");
        await client.SetTargetOkAsync(owner, Year, TargetScope.Month, 4, "50.000");
        await client.SetTargetOkAsync(owner, Year, TargetScope.Month, 12, "1.000.000");

        var sheet = await client.TargetYearOkAsync(owner, Year);
        sheet.Month(3).Optional("target").ShouldBeNull();
        sheet.Quarter(1).Text("target").ShouldBe("300000");
        sheet.Quarter(1).Text("monthsTotal").ShouldBe("300000");
        sheet.Quarter(2).Text("target").ShouldBe("50000");
        sheet.Quarter(3).Optional("target").ShouldBeNull();
        sheet.Quarter(3).Optional("monthsTotal").ShouldBeNull();
        sheet.Quarter(4).Text("target").ShouldBe("1000000");
        sheet.YearTotal().Text("target").ShouldBe("1350000");

        // Elle çeyrek hedefi yılı değiştirmez; ay hedefi olmayan çeyrekte fark yok.
        await client.SetTargetOkAsync(owner, Year, TargetScope.Quarter, 3, "700.000");
        var manual = await client.TargetYearOkAsync(owner, Year);
        manual.Quarter(3).Text("target").ShouldBe("700000");
        manual.Quarter(3).Text("manualTarget").ShouldBe("700000");
        manual.Quarter(3).Optional("monthsTotal").ShouldBeNull();
        manual.Quarter(3).Optional("difference").ShouldBeNull();
        manual.Quarter(3).Optional("differenceDirection").ShouldBeNull();
        manual.YearTotal().Text("target").ShouldBe("1350000");

        // Toplamlar saklanmaz: yalnız konan ay ve elle çeyrek hedefleri kayıttır.
        var rows = await factory.TargetsAsync(tenant);
        rows.Select(t => (t.Year, t.Scope, t.Index, t.Amount))
            .ShouldBe([
                (Year, TargetScope.Month, 1, 100_000m),
                (Year, TargetScope.Month, 2, 200_000m),
                (Year, TargetScope.Month, 4, 50_000m),
                (Year, TargetScope.Month, 12, 1_000_000m),
                (Year, TargetScope.Quarter, 3, 700_000m),
            ]);
        var quarterVersion = rows.Single(t => t.Scope == TargetScope.Quarter).Version;

        // Ay hedefi değişince çeyrek ve yıl, hiçbir toplam kaydı yazılmadan güncellenir.
        await client.SetTargetOkAsync(owner, Year, TargetScope.Month, 2, "250.000");
        var updated = await client.TargetYearOkAsync(owner, Year);
        updated.Quarter(1).Text("target").ShouldBe("350000");
        updated.YearTotal().Text("target").ShouldBe("1400000");
        var after = await factory.TargetsAsync(tenant);
        after.Count.ShouldBe(5);
        after.Single(t => t.Scope == TargetScope.Quarter).Version.ShouldBe(quarterVersion);
        (await factory.TargetChangesAsync(tenant)).Count.ShouldBe(6);
    }

    [Fact]
    public async Task SetTarget_ManualQuarter_DifferenceAndRemove()
    {
        using var client = factory.CreateClient();
        var (_, owner) = await client.TargetTenantAsync(factory, "Elle Çeyrek");
        foreach (var month in new[] { 10, 11, 12 })
        {
            await client.SetTargetOkAsync(owner, Year, TargetScope.Month, month, "400.000");
        }

        // Ay toplamı elle hedeften düşük.
        var lower = await client.SetTargetOkAsync(owner, Year, TargetScope.Quarter, 4, "1.300.000");
        lower.Text("scope").ShouldBe("quarter");
        lower.Text("target").ShouldBe("1300000");
        lower.Text("monthsTotal").ShouldBe("1200000");
        lower.Text("difference").ShouldBe("100000");
        lower.Text("differenceDirection").ShouldBe("lower");
        var sheet = await client.TargetYearOkAsync(owner, Year);
        sheet.Quarter(4).Text("target").ShouldBe("1300000");
        sheet.Quarter(4).Text("manualTarget").ShouldBe("1300000");
        sheet.Quarter(4).Text("monthsTotal").ShouldBe("1200000");
        sheet.Quarter(4).Text("difference").ShouldBe("100000");
        sheet.Quarter(4).Text("differenceDirection").ShouldBe("lower");
        sheet.Quarter(4).OptionalVersion().ShouldNotBeNull();
        sheet.YearTotal().Text("target").ShouldBe("1200000");

        // Ay toplamı yüksek.
        var higher = await client.SetTargetOkAsync(
            owner,
            Year,
            TargetScope.Quarter,
            4,
            "1.100.000"
        );
        higher.Text("difference").ShouldBe("100000");
        higher.Text("differenceDirection").ShouldBe("higher");

        // Ay hedefi değişince fark yeniden hesaplanır.
        await client.SetTargetOkAsync(owner, Year, TargetScope.Month, 12, "300.000");
        var recalculated = await client.TargetDetailOkAsync(owner, Year, TargetScope.Quarter, 4);
        recalculated.Text("monthsTotal").ShouldBe("1100000");
        recalculated.Optional("difference").ShouldBeNull();
        await client.SetTargetOkAsync(owner, Year, TargetScope.Month, 12, "400.000");

        // Eşit: elle hedef kalır, fark alanları yok (spec 0015 AC-3, R-08).
        var equal = await client.SetTargetOkAsync(owner, Year, TargetScope.Quarter, 4, "1.200.000");
        equal.Text("target").ShouldBe("1200000");
        equal.Text("monthsTotal").ShouldBe("1200000");
        equal.Optional("difference").ShouldBeNull();
        equal.Optional("differenceDirection").ShouldBeNull();
        var equalSheet = await client.TargetYearOkAsync(owner, Year);
        equalSheet.Quarter(4).Text("manualTarget").ShouldBe("1200000");
        equalSheet.Quarter(4).Optional("difference").ShouldBeNull();
        equalSheet.Quarter(4).Optional("differenceDirection").ShouldBeNull();

        // Kaldır: çeyrek hedefi yeniden ay toplamı.
        var removed = await client.RemoveTargetOkAsync(owner, Year, TargetScope.Quarter, 4);
        removed.Optional("target").ShouldBeNull();
        removed.Text("monthsTotal").ShouldBe("1200000");
        removed.Optional("difference").ShouldBeNull();
        removed
            .HistoryRows()
            .Select(h => (h.Kind, h.Previous, h.Value))
            .ShouldBe([
                ("set", null, "1300000"),
                ("changed", "1300000", "1100000"),
                ("changed", "1100000", "1200000"),
                ("removed", "1200000", null),
            ]);
        var restored = await client.TargetYearOkAsync(owner, Year);
        restored.Quarter(4).Text("target").ShouldBe("1200000");
        restored.Quarter(4).Optional("manualTarget").ShouldBeNull();
        restored.Quarter(4).Optional("difference").ShouldBeNull();
        restored.YearTotal().Text("target").ShouldBe("1200000");
    }

    [Theory]
    [InlineData("0", TargetRequests.AmountInvalidMessage)]
    [InlineData("-5", TargetRequests.AmountInvalidMessage)]
    [InlineData("-450.000", TargetRequests.AmountInvalidMessage)]
    [InlineData("450.000,50", TargetRequests.AmountInvalidMessage)]
    [InlineData("450000,5", TargetRequests.AmountInvalidMessage)]
    [InlineData("45.00", TargetRequests.AmountInvalidMessage)]
    [InlineData("on bin", TargetRequests.AmountInvalidMessage)]
    [InlineData("", TargetRequests.AmountInvalidMessage)]
    [InlineData("   ", TargetRequests.AmountInvalidMessage)]
    [InlineData("1.000.000.000.000", TargetRequests.AmountTooLargeMessage)]
    [InlineData("1000000000000", TargetRequests.AmountTooLargeMessage)]
    public async Task SetTarget_InvalidAmount_NothingWritten(string amount, string message)
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.TargetTenantAsync(factory, "Geçersiz Tutar");
        await client.SetTargetOkAsync(owner, Year, TargetScope.Month, 12, "450.000");
        await client.SetTargetOkAsync(owner, Year, TargetScope.Quarter, 4, "500.000");
        var before = await factory.TargetStateAsync(tenant);
        var sheet = await client.TargetYearOkAsync(owner, Year);

        var attempts = new (TargetScope Scope, int Index, uint? Version)[]
        {
            (TargetScope.Month, 12, sheet.Month(12).OptionalVersion()),
            (TargetScope.Month, 1, null),
            (TargetScope.Quarter, 4, sheet.Quarter(4).OptionalVersion()),
            (TargetScope.Quarter, 1, null),
        };
        foreach (var (scope, index, version) in attempts)
        {
            using var response = await client.SetTargetAsync(
                owner,
                Year,
                scope,
                index,
                amount,
                version
            );
            var problem = await response.ShouldBeProblemAsync(
                HttpStatusCode.BadRequest,
                "request.validation_failed"
            );
            problem.FieldErrors().ShouldBe([("amount", message)]);
        }

        (await factory.TargetStateAsync(tenant)).ShouldBe(before);
        (await client.TargetYearOkAsync(owner, Year)).GetRawText().ShouldBe(sheet.GetRawText());
    }

    [Fact]
    public async Task SetTarget_HistoryAndEvent()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.TargetTenantAsync(factory, "Tarihçe");
        var at = factory.Clock.GetUtcNow();

        await client.SetTargetOkAsync(owner, Year, TargetScope.Month, 12, "450.000");
        await client.SetTargetOkAsync(owner, Year, TargetScope.Month, 12, "400.000");
        await client.SetTargetOkAsync(owner, Year, TargetScope.Quarter, 4, "1.000.000");
        var month = await client.RemoveTargetOkAsync(owner, Year, TargetScope.Month, 12);
        var quarter = await client.TargetDetailOkAsync(owner, Year, TargetScope.Quarter, 4);

        // Panel: oluş sırasıyla eski ve yeni değer, kim, ne zaman; ay ve elle çeyrek ayrı ayrı.
        month
            .HistoryRows()
            .ShouldBe([
                ("set", null, "450000", false),
                ("changed", "450000", "400000", false),
                ("removed", "400000", null, false),
            ]);
        quarter.HistoryRows().ShouldBe([("set", null, "1000000", false)]);
        foreach (var entry in month.History().Concat(quarter.History()))
        {
            entry.Text("userName").ShouldBe(tenant.UserName);
            entry.GetProperty("occurredAt").GetDateTimeOffset().ShouldBe(at);
        }

        // Veritabanı: tarihçe satırları kaldırmadan sonra da durur; her biri için bir "Hedef değişti" olayı.
        var targets = await factory.TargetsAsync(tenant);
        var monthTarget = targets.Single(t => t.Scope == TargetScope.Month);
        var quarterTarget = targets.Single(t => t.Scope == TargetScope.Quarter);
        monthTarget.Amount.ShouldBeNull();
        var changes = await factory.TargetChangesAsync(tenant);
        changes
            .Select(c => (c.TargetId, c.PreviousAmount, c.Amount, c.ChangedBy))
            .ShouldBe([
                (monthTarget.Id, null, 450_000m, tenant.UserId),
                (monthTarget.Id, 450_000m, 400_000m, tenant.UserId),
                (quarterTarget.Id, null, 1_000_000m, tenant.UserId),
                (monthTarget.Id, 400_000m, null, tenant.UserId),
            ]);
        var events = await factory.TargetEventsAsync(tenant);
        events.Count.ShouldBe(changes.Count);
        for (var i = 0; i < changes.Count; i++)
        {
            var (change, entry) = (changes[i], events[i]);
            var target = change.TargetId == monthTarget.Id ? monthTarget : quarterTarget;
            entry.Type.ShouldBe(EventLogType.TargetChanged);
            entry.EntityType.ShouldBe(EventLogEntry.TargetEntityType);
            entry.EntityId.ShouldBe(target.Id);
            entry.RelatedEntityId.ShouldBe(change.Id);
            entry.Amount.ShouldBe(change.Amount);
            entry.PreviousAmount.ShouldBe(change.PreviousAmount);
            entry.TargetScope.ShouldBe(target.Scope);
            entry.Period.ShouldBe(new Period(Year, 12));
            entry.PastMonthCorrection.ShouldBe(false);
            entry.UserId.ShouldBe(tenant.UserId);
            entry.OccurredAt.ShouldBe(at);
            entry.FromStatus.ShouldBeNull();
            entry.ToStatus.ShouldBeNull();
        }
    }

    /// <summary>
    /// Ay sınırı İstanbul saatine göre (plan R6): 30 Kasım 20:30Z = 23:30 İstanbul (Kasım), 30 Kasım 21:30Z =
    /// 1 Aralık 00:30 İstanbul (Aralık). Aralık'ta Kasım hedefi ve 3. çeyreğin elle hedefi geçmiş ay
    /// düzeltmesidir; Aralık hedefi ve 4. çeyreğin elle hedefi değildir.
    /// </summary>
    [Fact]
    public async Task SetTarget_PastMonth_Flagged_IstanbulBoundary()
    {
        using var setup = factory.CreateClient();
        var (tenant, _) = await setup.TargetTenantAsync(factory, "Geçmiş Ay");

        await using (
            var november = factory.AtInstant(
                new DateTimeOffset(2026, 11, 30, 20, 30, 0, TimeSpan.Zero)
            )
        )
        {
            using var client = november.CreateClient();
            var owner = await client.TokenForAsync(factory, tenant);
            (await client.TargetDetailOkAsync(owner, Year, TargetScope.Month, 11))
                .GetProperty("pastPeriod")
                .GetBoolean()
                .ShouldBeFalse();
            (await client.SetTargetOkAsync(owner, Year, TargetScope.Month, 11, "450.000"))
                .HistoryRows()
                .ShouldBe([("set", null, "450000", false)]);
        }

        await using var december = factory.AtInstant(
            new DateTimeOffset(2026, 11, 30, 21, 30, 0, TimeSpan.Zero)
        );
        using var app = december.CreateClient();
        var session = await app.TokenForAsync(factory, tenant);
        var expected = new (TargetScope Scope, int Index, bool Past)[]
        {
            (TargetScope.Month, 11, true),
            (TargetScope.Month, 12, false),
            (TargetScope.Quarter, 4, false),
            (TargetScope.Quarter, 3, true),
        };
        foreach (var (scope, index, past) in expected)
        {
            (await app.TargetDetailOkAsync(session, Year, scope, index))
                .GetProperty("pastPeriod")
                .GetBoolean()
                .ShouldBe(past, $"{scope} {index}");
            var detail = await app.SetTargetOkAsync(session, Year, scope, index, "400.000");
            detail.History().Last().GetProperty("pastMonthCorrection").GetBoolean().ShouldBe(past);
        }

        // Kasım'ın önceki satırı işaretsiz kalır; olaylar tarihçeyle aynı işareti taşır.
        (await app.TargetDetailOkAsync(session, Year, TargetScope.Month, 11))
            .HistoryRows()
            .ShouldBe([("set", null, "450000", false), ("changed", "450000", "400000", true)]);
        var changes = await factory.TargetChangesAsync(tenant);
        var events = await factory.TargetEventsAsync(tenant);
        events.Select(e => e.PastMonthCorrection).ShouldBe([false, true, false, false, true]);
        events.Select(e => e.RelatedEntityId).ShouldBe(changes.Select(c => (Guid?)c.Id));
        events
            .Select(e => e.Period)
            .ShouldBe([
                new Period(Year, 11),
                new Period(Year, 11),
                new Period(Year, 12),
                new Period(Year, 12),
                new Period(Year, 9),
            ]);
    }

    /// <summary>
    /// Yılbaşı İstanbul saatine göre (plan R6): 31 Aralık 20:30Z = 23:30 İstanbul (2026), 31 Aralık 21:30Z = 1
    /// Ocak 2027 00:30 İstanbul. Seçilebilir yıllar geçen, bu ve gelecek yıldır; varsayılan bu yıl.
    /// </summary>
    [Fact]
    public async Task GetTargetYear_SelectableYears_NewYearBoundary()
    {
        using var setup = factory.CreateClient();
        var (tenant, owner) = await setup.TargetTenantAsync(factory, "Yılbaşı");
        var current = await setup.TargetYearOkAsync(owner);
        current.GetProperty("year").GetInt32().ShouldBe(2026);
        current.SelectableYears().ShouldBe([2025, 2026, 2027]);

        await using (
            var eve = factory.AtInstant(new DateTimeOffset(2026, 12, 31, 20, 30, 0, TimeSpan.Zero))
        )
        {
            using var client = eve.CreateClient();
            var session = await client.TokenForAsync(factory, tenant);
            var sheet = await client.TargetYearOkAsync(session);
            sheet.GetProperty("year").GetInt32().ShouldBe(2026);
            sheet.SelectableYears().ShouldBe([2025, 2026, 2027]);
            (await client.TargetYearOkAsync(session, 2025))
                .SelectableYears()
                .ShouldBe([2025, 2026, 2027]);
            using var tooFar = await client.TargetYearAsync(session, 2028);
            await tooFar.ShouldBeProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
            using var setTooFar = await client.SetTargetAsync(
                session,
                2028,
                TargetScope.Month,
                1,
                "100.000",
                null
            );
            await setTooFar.ShouldBeProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        }

        await using var newYear = factory.AtInstant(
            new DateTimeOffset(2026, 12, 31, 21, 30, 0, TimeSpan.Zero)
        );
        using var app = newYear.CreateClient();
        var owner2027 = await app.TokenForAsync(factory, tenant);
        var year = await app.TargetYearOkAsync(owner2027);
        year.GetProperty("year").GetInt32().ShouldBe(2027);
        year.SelectableYears().ShouldBe([2026, 2027, 2028]);
        year.Month(1).Text("actual").ShouldBe("0");
        year.Month(2).Optional("actual").ShouldBeNull();
        (await app.TargetYearOkAsync(owner2027, 2028))
            .GetProperty("year")
            .GetInt32()
            .ShouldBe(2028);
        using (var past = await app.TargetYearAsync(owner2027, 2025))
        {
            await past.ShouldBeProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        }

        using (
            var setPast = await app.SetTargetAsync(
                owner2027,
                2025,
                TargetScope.Month,
                12,
                "100.000",
                null
            )
        )
        {
            await setPast.ShouldBeProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        }

        (await app.SetTargetOkAsync(owner2027, 2028, TargetScope.Month, 1, "100.000"))
            .Text("target")
            .ShouldBe("100000");
        (await factory.TargetsAsync(tenant)).Select(t => t.Year).ShouldBe([2028]);
    }

    [Fact]
    public async Task SetTarget_YearOutOfRange_NotFound()
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.TargetTenantAsync(factory, "Aralık Dışı");
        await client.SetTargetOkAsync(owner, Year, TargetScope.Month, 12, "450.000");
        var before = await factory.TargetStateAsync(tenant);

        foreach (var year in new[] { 1, 2024, 2028, 9999 })
        {
            using var sheet = await client.TargetYearAsync(owner, year);
            await sheet.ShouldBeProblemAsync(HttpStatusCode.NotFound, "resource.not_found");
        }

        var periods = new (int Year, TargetScope Scope, int Index)[]
        {
            (2024, TargetScope.Month, 12),
            (2028, TargetScope.Month, 1),
            (2028, TargetScope.Quarter, 1),
            (Year, TargetScope.Month, 0),
            (Year, TargetScope.Month, 13),
            (Year, TargetScope.Quarter, 0),
            (Year, TargetScope.Quarter, 5),
        };
        foreach (var (year, scope, index) in periods)
        {
            var where = $"{year} {scope} {index}";
            using (var detail = await client.TargetDetailAsync(owner, year, scope, index))
            {
                (await detail.NotFoundBodyAsync()).ShouldNotBeNull(where);
            }

            using (
                var set = await client.SetTargetAsync(owner, year, scope, index, "100.000", null)
            )
            {
                (await set.NotFoundBodyAsync()).ShouldNotBeNull(where);
            }

            using var remove = await client.RemoveTargetAsync(owner, year, scope, index, 1);
            (await remove.NotFoundBodyAsync()).ShouldNotBeNull(where);
        }

        (await factory.TargetStateAsync(tenant)).ShouldBe(before);
    }
}
