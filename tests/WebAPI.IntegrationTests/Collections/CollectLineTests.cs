using System.Net;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;

namespace CompanyScorecard.WebAPI.IntegrationTests.Collections;

/// <summary>
/// Spec 0012 — AC-1 (tam tahsilat, Sahip ve Finans), AC-2 (kısmi tahsilat ve kalan satır, tekrar bölme,
/// ₺0,02'de ₺0,01, iş AKTİF kalır), AC-3 (tutar sınırları; hiçbir şey yazılmaz), AC-4 (tarih ve not
/// sınırları), AC-9 (olay satırları ve geçmiş ay işareti), AC-10 (tahsil edilmiş satır ve eşzamanlı
/// tahsilat). Her senaryoda veritabanından Σ satır = sözleşme tutarı (plan R1). Bugün 2026-12-06
/// (İstanbul); işler 2026-11-05'te kazanılır, satırlar Kasım'dan başlar.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class CollectLineTests(ApiFactory factory)
{
    private static readonly DateOnly WonDate = new(2026, 11, 5);

    [Fact]
    public async Task CollectLine_Full_OwnerAndFinance()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Tam Tahsilat"
        );
        var (_, job) = await client.WonJobAsync(owner, customer, "Tam", WonDate, "1.250.000,50", 3);
        var lines = job.JobLines();
        lines.Select(l => l.Text("status")).ShouldBe(["overdue", "pending", "pending"]);
        var today = factory.Today();

        // Sahip GECİKTİ satırı, Finans BEKLİYOR satırı tam tutarla tahsil eder.
        var cases = new[]
        {
            (Session: owner, Line: lines[0], Date: today, Note: (string?)"Havale · dekont 42"),
            (Session: finance, Line: lines[1], Date: new DateOnly(2026, 12, 1), Note: null),
        };
        foreach (var (session, line, date, note) in cases)
        {
            var before = await client.LineOkAsync(session, line.Id());
            var collectedAt = factory.Clock.GetUtcNow();

            var collected = await client.CollectOkAsync(
                session,
                line.Id(),
                "416.666,83",
                date,
                note
            );

            collected.Text("status").ShouldBe("collected");
            collected.Text("amount").ShouldBe(line.Text("amount"));
            collected.Text("collectedDate").ShouldBe(date.Iso());
            collected.OptionalText("note").ShouldBe(note);
            collected.Has("overdueDays").ShouldBeFalse();
            collected.GetProperty("collectedAt").GetDateTimeOffset().ShouldBe(collectedAt);
            collected.Version().ShouldNotBe(before.Version());
            collected
                .GetProperty("events")
                .EnumerateArray()
                .Select(e =>
                    (e.Text("type"), e.Text("amount"), e.GetProperty("partial").GetBoolean())
                )
                .ShouldBe([("collected", line.Text("amount"), false)]);
            (await client.LineOkAsync(session, line.Id()))
                .GetRawText()
                .ShouldBe(collected.GetRawText());
        }

        var ownerLine = await client.LineOkAsync(finance, lines[0].Id());
        ownerLine.Text("collectedBy").ShouldBe(tenant.UserName);
        var financeLine = await client.LineOkAsync(owner, lines[1].Id());
        financeLine.Text("collectedBy").ShouldStartWith("Finans ");

        var stored = await factory.LinesOfJobAsync(tenant, job.JobId());
        stored.Count.ShouldBe(3);
        stored[0].Status.ShouldBe(RevenueLineStatus.Collected);
        stored[0].Amount.ShouldBe(416_666.83m);
        stored[0].CollectedDate.ShouldBe(today);
        stored[0].CollectedNote.ShouldBe("Havale · dekont 42");
        stored[0].CollectedBy.ShouldBe(tenant.UserId);
        stored[0].CollectedAt.ShouldNotBeNull();
        stored[1].Status.ShouldBe(RevenueLineStatus.Collected);
        stored[1].CollectedNote.ShouldBeNull();
        stored[1].CollectedBy.ShouldNotBe(tenant.UserId);
        stored[2].Status.ShouldBe(RevenueLineStatus.Pending);
        stored[2].CollectedDate.ShouldBeNull();
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
    }

    [Fact]
    public async Task CollectLine_Partial_RemainderLineAndSum()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Kısmi Tahsilat"
        );
        var (quote, job) = await client.WonJobAsync(
            owner,
            customer,
            "Kısmi",
            WonDate,
            "1.250.000,50",
            3
        );
        var november = job.JobLines()[0];
        november.Text("amount").ShouldBe("416666.83");
        var today = factory.Today();

        var preview = await client.PreviewCollectOkAsync(
            finance,
            november.Id(),
            "250.000,00",
            today
        );
        preview.Text("remaining").ShouldBe("166666.83");
        preview.GetProperty("partial").GetBoolean().ShouldBeTrue();
        preview.Text("actualMonth").ShouldBe("2026-12");
        preview.GetProperty("pastMonth").GetBoolean().ShouldBeFalse();

        var collected = await client.CollectOkAsync(finance, november.Id(), "250.000,00", today);

        collected.Text("status").ShouldBe("collected");
        collected.Text("amount").ShouldBe("250000.00");
        collected.Text("period").ShouldBe("2026-11");
        var stored = await factory.LinesOfJobAsync(tenant, job.JobId());
        stored.Count.ShouldBe(4);
        stored
            .Select(l => (l.Period.ToString(), l.Amount, l.Status))
            .ShouldBe([
                ("2026-11", 250_000.00m, RevenueLineStatus.Collected),
                ("2026-11", 166_666.83m, RevenueLineStatus.Pending),
                ("2026-12", 416_666.83m, RevenueLineStatus.Pending),
                ("2027-01", 416_666.84m, RevenueLineStatus.Pending),
            ]);
        stored[1].Sequence.ShouldBeGreaterThan(stored[0].Sequence);
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());

        // Kalan satır aynı dönemde, dönemi geçtiği için hemen GECİKTİ; geçmişinde "bölünerek oluştu".
        var remainder = await client.LineOkAsync(owner, stored[1].Id);
        remainder.Text("status").ShouldBe("overdue");
        remainder.GetProperty("overdueDays").GetInt32().ShouldBe(6);
        remainder.Text("amount").ShouldBe("166666.83");
        remainder.Text("jobNumber").ShouldBe(job.Text("number"));
        remainder.GetProperty("jobId").GetGuid().ShouldBe(job.JobId());
        remainder
            .GetProperty("events")
            .EnumerateArray()
            .Select(e => (e.Text("type"), e.Text("amount"), e.Text("period")))
            .ShouldBe([("split_created", "166666.83", "2026-11")]);
        collected
            .GetProperty("events")
            .EnumerateArray()
            .Select(e => (e.Text("type"), e.Text("amount")))
            .ShouldBe([("collected", "250000.00"), ("split", "166666.83")]);
        collected.GetProperty("events")[0].GetProperty("partial").GetBoolean().ShouldBeTrue();

        // Teklif panelindeki iş bölümü bölünmüş satırları ayrı listeler (Req 14).
        (await client.JobOkAsync(owner, quote.Id()))
            .JobLines()
            .Select(l => (l.Text("period"), l.Text("amount"), l.Text("status")))
            .ShouldBe([
                ("2026-11", "250000.00", "collected"),
                ("2026-11", "166666.83", "overdue"),
                ("2026-12", "416666.83", "pending"),
                ("2027-01", "416666.84", "pending"),
            ]);

        // ₺0,02'lik satırda ₺0,01 kabul; kalan ₺0,01.
        var (_, small) = await client.WonJobAsync(owner, customer, "Küçük", WonDate, "0,06", 3);
        await client.CollectOkAsync(owner, small.JobLines()[2].Id(), "0,01", today);
        (await factory.LinesOfJobAsync(tenant, small.JobId()))
            .Select(l => (l.Period.ToString(), l.Amount, l.Status))
            .ShouldBe([
                ("2026-11", 0.02m, RevenueLineStatus.Pending),
                ("2026-12", 0.02m, RevenueLineStatus.Pending),
                ("2027-01", 0.01m, RevenueLineStatus.Collected),
                ("2027-01", 0.01m, RevenueLineStatus.Pending),
            ]);
        await factory.ShouldKeepContractSumAsync(tenant, small.JobId());
    }

    [Fact]
    public async Task CollectLine_RemainderCollectedAgain()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Tekrar Bölme"
        );
        var (quote, job) = await client.WonJobAsync(
            owner,
            customer,
            "Tekrar",
            WonDate,
            "1.000,00",
            2
        );
        var today = factory.Today();
        var first = job.JobLines()[0];

        await client.CollectOkAsync(finance, first.Id(), "100,00", today);
        var second = (await factory.LinesOfJobAsync(tenant, job.JobId()))[1];
        second.Amount.ShouldBe(400m);
        await client.CollectOkAsync(owner, second.Id, "150,50", today);
        var third = (await factory.LinesOfJobAsync(tenant, job.JobId()))[2];
        third.Amount.ShouldBe(249.50m);
        third.Status.ShouldBe(RevenueLineStatus.Pending);
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());

        // Bölünerek oluşan satır da tam tahsil edilir; işin tüm satırları tahsil edilse de iş AKTİF kalır.
        await client.CollectOkAsync(finance, third.Id, "249,50", today);
        await client.CollectOkAsync(finance, job.JobLines()[1].Id(), "500,00", today);

        var stored = await factory.LinesOfJobAsync(tenant, job.JobId());
        stored
            .Select(l => (l.Period.ToString(), l.Amount, l.Status))
            .ShouldBe([
                ("2026-11", 100.00m, RevenueLineStatus.Collected),
                ("2026-11", 150.50m, RevenueLineStatus.Collected),
                ("2026-11", 249.50m, RevenueLineStatus.Collected),
                ("2026-12", 500.00m, RevenueLineStatus.Collected),
            ]);
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
        var reloaded = await client.JobOkAsync(owner, quote.Id());
        reloaded.Text("status").ShouldBe("active");
        reloaded.JobLines().Select(l => l.Text("status")).ShouldAllBe(s => s == "collected");
        reloaded.JobLines().Length.ShouldBe(4);

        // Ara satırın geçmişi: bölünerek oluştu, tahsil edildi (kısmi), bölündü.
        (await client.LineOkAsync(owner, second.Id))
            .GetProperty("events")
            .EnumerateArray()
            .Select(e => (e.Text("type"), e.Text("amount")))
            .ShouldBe([("split_created", "400.00"), ("collected", "150.50"), ("split", "249.50")]);
    }

    [Theory]
    [InlineData("0", "Tutar 0'dan büyük olmalı.")]
    [InlineData("-5", "Tutar 0'dan büyük olmalı.")]
    [InlineData("416.666,84", "Tahsil edilen tutar satır tutarını (₺416.666,83) aşamaz.")]
    [InlineData("1.000.000,00", "Tahsil edilen tutar satır tutarını (₺416.666,83) aşamaz.")]
    [InlineData("100,005", "Tutar en fazla iki ondalık basamak olabilir.")]
    [InlineData("100,000", "Tutar en fazla iki ondalık basamak olabilir.")]
    [InlineData("0,001", "Tutar en fazla iki ondalık basamak olabilir.")]
    [InlineData("1.5", "Tutarı 1.250.000,50 biçiminde girin.")]
    [InlineData("1.50", "Tutarı 1.250.000,50 biçiminde girin.")]
    [InlineData("250000.00", "Tutarı 1.250.000,50 biçiminde girin.")]
    [InlineData("12a", "Tutarı 1.250.000,50 biçiminde girin.")]
    [InlineData("", "Tahsil edilen tutarı girin.")]
    [InlineData("   ", "Tahsil edilen tutarı girin.")]
    public async Task CollectLine_InvalidAmount_FieldErrorNothingWritten(
        string amount,
        string message
    )
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Geçersiz Tutar"
        );
        var (quote, job) = await client.WonJobAsync(
            owner,
            customer,
            "Tutar",
            WonDate,
            "1.250.000,50",
            3
        );
        var line = await client.LineOkAsync(finance, job.JobLines()[0].Id());
        var jobBefore = await client.JobOkAsync(owner, quote.Id());
        var before = await factory.CollectionStateAsync(tenant);
        var today = factory.Today();

        using var response = await client.CollectAsync(
            finance,
            line.Id(),
            CollectionRequests.CollectBody(amount, today, line.Version())
        );

        var problem = await response.ShouldBeProblemAsync(
            HttpStatusCode.BadRequest,
            "request.validation_failed"
        );
        problem.FieldErrors().ShouldBe([("amount", message)]);
        using var preview = await client.PreviewCollectAsync(finance, line.Id(), amount, today);
        (await preview.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "request.validation_failed"))
            .FieldErrors()
            .ShouldBe([("amount", message)]);

        (await factory.CollectionStateAsync(tenant)).ShouldBe(before);
        (await client.LineOkAsync(finance, line.Id())).GetRawText().ShouldBe(line.GetRawText());
        (await client.JobOkAsync(owner, quote.Id())).GetRawText().ShouldBe(jobBefore.GetRawText());
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());

        // Sınırlar kabul: satır tutarının tamamı ve 0,01.
        (await client.PreviewCollectOkAsync(finance, line.Id(), "416.666,83", today))
            .Text("remaining")
            .ShouldBe("0.00");
        (await client.PreviewCollectOkAsync(finance, line.Id(), "0,01", today))
            .Text("remaining")
            .ShouldBe("416666.82");
    }

    /// <summary>
    /// Review round 1 F-1 (plan A-5): tutar tr-TR biçimindedir ve teklif tutarıyla aynı kuralla okunur
    /// (<c>QuoteAmount.TryParse</c>): nokta yalnız üçlü binlik ayraç, ondalık virgül.
    /// </summary>
    [Fact]
    public async Task CollectPreview_TurkishAmount_ReadLikeQuoteAmount()
    {
        using var client = factory.CreateClient();
        var (_, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Tutar Biçimi"
        );
        var (_, job) = await client.WonJobAsync(
            owner,
            customer,
            "Biçim",
            WonDate,
            "1.250.000,50",
            3
        );
        var line = job.JobLines()[0];
        var today = factory.Today();

        // Review round 2 M-1 (plan A-7): yanıt sunucunun okuduğu tutarı da döner; onay adımı onu gösterir.
        (string Amount, string Read, string Remaining)[] cases =
        [
            ("1.500", "1500.00", "415166.83"),
            ("0.010", "10.00", "416656.83"),
            ("250.000,00", "250000.00", "166666.83"),
            ("416.666,83", "416666.83", "0.00"),
            ("250000", "250000.00", "166666.83"),
            (" 1.250,5 ", "1250.50", "415416.33"),
        ];
        foreach (var (amount, read, remaining) in cases)
        {
            var preview = await client.PreviewCollectOkAsync(finance, line.Id(), amount, today);
            preview.Text("amount").ShouldBe(read, amount);
            preview.Text("remaining").ShouldBe(remaining, amount);
        }

        var collected = await client.CollectOkAsync(finance, line.Id(), "1.500", today);
        collected.Text("amount").ShouldBe("1500.00");
    }

    [Fact]
    public async Task CollectLine_DateAndNote_Rules()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Tarih Not"
        );
        var (_, job) = await client.WonJobAsync(owner, customer, "Tarih", WonDate, "4.000", 4);
        var lines = job.JobLines();
        lines.Select(l => l.Text("period")).ShouldBe(["2026-11", "2026-12", "2027-01", "2027-02"]);
        var today = factory.Today();

        // Reddedilir: yarın, kazanma tarihinden bir gün önce, 501 karakterli not; hiçbir şey yazılmaz.
        var february = await client.LineOkAsync(finance, lines[3].Id());
        var before = await factory.CollectionStateAsync(tenant);
        var rejected = new (DateOnly Date, string? Note, string Field, string Message)[]
        {
            (today.AddDays(1), null, "date", "Tahsilat tarihi bugünden ileri olamaz."),
            (
                WonDate.AddDays(-1),
                null,
                "date",
                "Tahsilat tarihi işin kazanma tarihinden (05.11.2026) önce olamaz."
            ),
            (today, new string('n', 501), "note", "Not en fazla 500 karakter olabilir."),
        };
        foreach (var (date, note, field, message) in rejected)
        {
            using var response = await client.CollectAsync(
                finance,
                february.Id(),
                CollectionRequests.CollectBody("1.000,00", date, february.Version(), note)
            );
            (
                await response.ShouldBeProblemAsync(
                    HttpStatusCode.BadRequest,
                    "request.validation_failed"
                )
            )
                .FieldErrors()
                .ShouldBe([(field, message)]);
        }

        (await factory.CollectionStateAsync(tenant)).ShouldBe(before);

        // Kabul: bugün, kazanma tarihi, satırın döneminden önceki gün (erken ödeme), 500 karakterli not.
        await client.CollectOkAsync(finance, lines[0].Id(), "1.000,00", today);
        await client.CollectOkAsync(finance, lines[1].Id(), "1.000,00", WonDate);
        var early = await client.CollectOkAsync(
            finance,
            lines[2].Id(),
            "1.000,00",
            new DateOnly(2026, 12, 1)
        );
        early.Text("period").ShouldBe("2027-01");
        early.Text("collectedDate").ShouldBe("2026-12-01");
        var longNote = new string('n', 500);
        (await client.CollectOkAsync(finance, lines[3].Id(), "1.000,00", today, longNote))
            .Text("note")
            .ShouldBe(longNote);

        (await factory.LinesOfJobAsync(tenant, job.JobId()))
            .Select(l => l.CollectedDate)
            .ShouldBe([today, WonDate, new DateOnly(2026, 12, 1), today]);
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
    }

    [Fact]
    public async Task CollectLine_EventRows_WithDetails()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Tahsilat Olayı"
        );
        var (_, job) = await client.WonJobAsync(
            owner,
            customer,
            "Olay",
            WonDate,
            "1.250.000,50",
            3
        );
        var line = job.JobLines()[1];
        var today = factory.Today();
        factory.Clock.Advance(TimeSpan.FromSeconds(7));
        var at = factory.Clock.GetUtcNow();
        var eventsBefore = await factory.EventCountAsync(tenant);

        await client.CollectOkAsync(finance, line.Id(), "250.000,00", today, "Gizli not metni");

        var stored = await factory.LinesOfJobAsync(tenant, job.JobId());
        var remainder = stored.Single(l =>
            l.Status == RevenueLineStatus.Pending && l.Period == new Period(2026, 12)
        );
        var events = await factory.LineEventsAsync(tenant, line.Id());
        (await factory.EventCountAsync(tenant)).ShouldBe(eventsBefore + 2);
        events.Select(e => e.Type).ShouldBe([EventLogType.Collected, EventLogType.LineSplit]);

        var collected = events[0];
        collected.OrganizationId.ShouldBe(tenant.OrganizationId);
        collected.EntityType.ShouldBe("revenue_line");
        collected.EntityId.ShouldBe(line.Id());
        collected.FromStatus.ShouldBeNull();
        collected.ToStatus.ShouldBeNull();
        collected.JobNumber.ShouldBe(job.Text("number"));
        collected.Period.ShouldBe(new Period(2026, 12));
        collected.Amount.ShouldBe(250_000m);
        collected.RemainingAmount.ShouldBe(166_666.83m);
        collected.Date.ShouldBe(today);
        collected.PastMonthCorrection.ShouldBe(false);
        collected.RelatedEntityId.ShouldBeNull();
        collected.OccurredAt.ShouldBe(at);
        collected.UserId.ShouldNotBe(tenant.UserId);

        var split = events[1];
        split.EntityId.ShouldBe(line.Id());
        split.RelatedEntityId.ShouldBe(remainder.Id);
        split.Amount.ShouldBe(250_000m);
        split.RemainingAmount.ShouldBe(166_666.83m);
        split.Period.ShouldBe(new Period(2026, 12));
        split.JobNumber.ShouldBe(job.Text("number"));
        split.ToStatus.ShouldBeNull();
        split.UserId.ShouldBe(collected.UserId);
        split.OccurredAt.ShouldBe(at);

        // Not metni olaya girmez (kişisel bilgi olabilir).
        typeof(EventLogEntry)
            .GetProperties()
            .Where(p => p.PropertyType == typeof(string))
            .SelectMany(p => events.Select(e => (string?)p.GetValue(e)))
            .ShouldAllBe(v => v == null || !v.Contains("Gizli"));

        // Geçmiş: aynı bölme olayı iki satırda iki yönden okunur.
        var detail = await client.LineOkAsync(owner, line.Id());
        var history = detail.GetProperty("events").EnumerateArray().ToArray();
        history[0].Text("type").ShouldBe("collected");
        history[0].Text("amount").ShouldBe("250000.00");
        history[0].Text("period").ShouldBe("2026-12");
        history[0].Text("date").ShouldBe(today.Iso());
        history[0].GetProperty("partial").GetBoolean().ShouldBeTrue();
        history[0].GetProperty("pastMonthCorrection").GetBoolean().ShouldBeFalse();
        history[0].GetProperty("occurredAt").GetDateTimeOffset().ShouldBe(at);
        history[0].Text("userName").ShouldStartWith("Finans ");
        history[1].Text("type").ShouldBe("split");
        history[1].Text("amount").ShouldBe("166666.83");
        history[1].Has("date").ShouldBeFalse();
        var created = (await client.LineOkAsync(owner, remainder.Id))
            .GetProperty("events")
            .EnumerateArray()
            .Single();
        created.Text("type").ShouldBe("split_created");
        created.Text("amount").ShouldBe("166666.83");
        created.Text("period").ShouldBe("2026-12");
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
    }

    [Fact]
    public async Task CollectLine_PastMonth_Flagged()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Geçmiş Ay"
        );
        var (_, job) = await client.WonJobAsync(owner, customer, "Geçmiş", WonDate, "300", 3);
        var lines = job.JobLines();
        var november = new DateOnly(2026, 11, 20);

        var preview = await client.PreviewCollectOkAsync(
            finance,
            lines[0].Id(),
            "100,00",
            november
        );
        preview.Text("actualMonth").ShouldBe("2026-11");
        preview.GetProperty("pastMonth").GetBoolean().ShouldBeTrue();
        preview.GetProperty("partial").GetBoolean().ShouldBeFalse();
        preview.Text("remaining").ShouldBe("0.00");

        var past = await client.CollectOkAsync(finance, lines[0].Id(), "100,00", november);
        past.GetProperty("events")[0]
            .GetProperty("pastMonthCorrection")
            .GetBoolean()
            .ShouldBeTrue();
        await client.CollectOkAsync(finance, lines[1].Id(), "100,00", new DateOnly(2026, 12, 2));

        (await factory.LineEventsAsync(tenant, lines[0].Id()))
            .Single()
            .PastMonthCorrection.ShouldBe(true);
        (await factory.LineEventsAsync(tenant, lines[1].Id()))
            .Single()
            .PastMonthCorrection.ShouldBe(false);
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
    }

    [Fact]
    public async Task CollectLine_AlreadyCollected_Conflict()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Tahsil Edilmiş"
        );
        var (_, job) = await client.WonJobAsync(owner, customer, "Tekrar", WonDate, "300", 3);
        var line = await client.LineOkAsync(finance, job.JobLines()[0].Id());
        var today = factory.Today();
        await client.CollectOkAsync(finance, line.Id(), "100,00", today);
        var collected = await client.LineOkAsync(finance, line.Id());
        var before = await factory.CollectionStateAsync(tenant);

        foreach (var session in new[] { finance, owner })
        {
            using var again = await client.CollectAsync(
                session,
                line.Id(),
                CollectionRequests.CollectBody("100,00", today, collected.Version())
            );
            await again.ShouldBeProblemAsync(
                HttpStatusCode.Conflict,
                "revenue_line.already_collected"
            );
            using var stale = await client.CollectAsync(
                session,
                line.Id(),
                CollectionRequests.CollectBody("50,00", today, line.Version())
            );
            await stale.ShouldBeProblemAsync(
                HttpStatusCode.Conflict,
                "revenue_line.already_collected"
            );
            using var preview = await client.PreviewCollectAsync(session, line.Id(), "1,00", today);
            await preview.ShouldBeProblemAsync(
                HttpStatusCode.Conflict,
                "revenue_line.already_collected"
            );
        }

        // Açık satırda eski sürüm: çakışma, hiçbir şey yazılmaz.
        var open = await client.LineOkAsync(finance, job.JobLines()[1].Id());
        using var conflict = await client.CollectAsync(
            finance,
            open.Id(),
            CollectionRequests.CollectBody("100,00", today, open.Version() + 1)
        );
        var problem = await conflict.ShouldBeProblemAsync(
            HttpStatusCode.Conflict,
            "revenue_line.concurrency_conflict"
        );
        problem.GetProperty("title").GetString().ShouldBe("Bu satır siz işlem yaparken değişti.");

        (await factory.CollectionStateAsync(tenant)).ShouldBe(before);
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
    }

    [Fact]
    public async Task CollectLine_Concurrent_OneWins()
    {
        using var setup = factory.CreateClient();
        var (tenant, owner, finance, customer) = await setup.CollectionTenantAsync(
            factory,
            "Eşzamanlı Tahsilat"
        );
        var (_, job) = await setup.WonJobAsync(owner, customer, "Yarış", WonDate, "1.200", 3);
        var today = factory.Today();

        foreach (var line in job.JobLines())
        {
            var current = await setup.LineOkAsync(owner, line.Id());
            var linesBefore = (await factory.LinesOfJobAsync(tenant, job.JobId())).Count;
            var eventsBefore = await factory.EventCountAsync(tenant);
            var clients = Enumerable.Range(0, 4).Select(_ => factory.CreateClient()).ToList();
            var responses = await Task.WhenAll(
                clients.Select(
                    (c, i) =>
                        c.CollectAsync(
                            i % 2 == 0 ? owner : finance,
                            current.Id(),
                            CollectionRequests.CollectBody(
                                $"{100 + i},00",
                                today,
                                current.Version()
                            )
                        )
                )
            );

            responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
            foreach (var loser in responses.Where(r => r.StatusCode != HttpStatusCode.OK))
            {
                loser.StatusCode.ShouldBe(HttpStatusCode.Conflict);
                var code = (await loser.ReadElementAsync()).Text("code");
                code.ShouldBeOneOf(
                    "revenue_line.concurrency_conflict",
                    "revenue_line.already_collected"
                );
            }

            (await factory.LinesOfJobAsync(tenant, job.JobId())).Count.ShouldBe(linesBefore + 1);
            (await factory.EventCountAsync(tenant)).ShouldBe(eventsBefore + 2);
            (await factory.LineEventsAsync(tenant, current.Id()))
                .Count(e => e.Type == EventLogType.Collected)
                .ShouldBe(1);
            await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
            foreach (var response in responses)
            {
                response.Dispose();
            }

            foreach (var c in clients)
            {
                c.Dispose();
            }
        }
    }
}
