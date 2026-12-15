using System.Net;
using System.Text.Json;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0032 — AC-2 (aylık tekrarlı: sözleşme = bedel × ay, REVİZYONDA'da son gönderilmiş tutar), AC-3 (ay ve
/// başlangıç sınırları sunucuda, en büyük tutar × 24 saklanır), AC-4 (elle satırlar dönem sırasıyla BEKLİYOR), AC-5
/// (önizlemede kalan/fazla; toplam tutmazsa hiçbir şey yazılmaz), AC-6 (elle sınırları sunucuda), AC-9 (olay kaydı,
/// iş yanıtında aylık bedel) ve AC-11 (yetki, kiracı, oturumsuz istek). Her test kendi kurumunu açar (sayaç ve
/// "hiçbir şey yazılmadı" denetimi kurum geneli).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuoteWinNewTemplatesTests(ApiFactory factory)
{
    private const string TotalRemaining =
        "Satırların toplamı sözleşme tutarına eşit olmalı (kalan ₺{0})."; // biçim: tr-TR, kuruşlu

    [Fact]
    public async Task WinQuote_Recurring_ContractIsAmountTimesMonths()
    {
        var (client, tenant, owner, customer) = await TenantAsync("Tekrarlı");
        var today = factory.Today();
        var sent = await client.SentAsync(owner, customer, "Bakım", today, today, "45.000,00");
        var body = QuoteWinRequests.WinBody(
            today,
            sent.Version(),
            QuoteWinRequests.Recurring,
            12,
            today.Month()
        );

        var preview = await client.PreviewBodyOkAsync(
            owner,
            sent.Id(),
            QuoteWinRequests.PreviewBodyOf(body)
        );
        preview.Text("contractAmount").ShouldBe("540000.00");
        preview.Text("total").ShouldBe("540000.00");
        preview.Text("difference").ShouldBe("0.00");
        preview.Has("errors").ShouldBeFalse();
        PreviewLines(preview)
            .ShouldBe(Enumerable.Range(0, 12).Select(i => (today.Month(i), "45000.00")));

        using (var response = await client.WinQuoteAsync(owner, sent.Id(), body))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await response.ReadElementAsync()).Text("amount").ShouldBe("45000.00");
        }

        var job = (await factory.JobsForQuoteAsync(tenant, sent.Id())).Single();
        job.Template.ShouldBe(AllocationTemplate.Recurring);
        job.ContractAmount.ShouldBe(540_000m);
        job.Installments.ShouldBe(12);
        job.StartPeriod.ToString().ShouldBe(today.Month());
        job.Lines.OrderBy(l => l.Period)
            .Select(l => (l.Period.ToString(), l.Amount, l.Status))
            .ShouldBe(
                Enumerable
                    .Range(0, 12)
                    .Select(i => (today.Month(i), 45_000m, RevenueLineStatus.Pending))
            );
        job.Lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);

        // Kuruşlu bedel: ₺1.234,57 × 3 = ₺3.703,71; kuruş farkı yok.
        var cents = await client.SentAsync(owner, customer, "Kuruş", today, today, "1.234,57");
        await client.WinOkAsync(owner, cents, today, QuoteWinRequests.Recurring, 3);
        var centJob = (await factory.JobsForQuoteAsync(tenant, cents.Id())).Single();
        centJob.ContractAmount.ShouldBe(3_703.71m);
        centJob.Lines.Select(l => l.Amount).ShouldBe([1_234.57m, 1_234.57m, 1_234.57m]);
    }

    [Fact]
    public async Task WinQuote_Recurring_Revised_UsesLastSentAmount()
    {
        var (client, tenant, owner, customer) = await TenantAsync("Tekrarlı Revizyon");
        var today = factory.Today();
        var revised = await client.RevisedAsync(
            owner,
            customer,
            "Tekrarlı R",
            today.AddDays(-3),
            today,
            "100.000"
        );
        revised = await client.UpdateRevisionOkAsync(owner, revised, "Tekrarlı R", "120.000");
        var rowsBefore = await factory.RevisionRowsAsync(tenant, revised.Id());

        var preview = await client.PreviewOkAsync(
            owner,
            revised.Id(),
            today,
            QuoteWinRequests.Recurring,
            3,
            today.Month(1)
        );
        preview.Text("contractAmount").ShouldBe("300000.00");

        var won = await client.WinOkAsync(
            owner,
            revised,
            today,
            QuoteWinRequests.Recurring,
            3,
            today.Month(1)
        );

        won.Text("amount").ShouldBe("100000.00");
        won.Has("draftRevision").ShouldBeFalse();
        var job = (await factory.JobsForQuoteAsync(tenant, revised.Id())).Single();
        job.ContractAmount.ShouldBe(300_000m);
        job.Lines.OrderBy(l => l.Period)
            .Select(l => (l.Period.ToString(), l.Amount))
            .ShouldBe([
                (today.Month(1), 100_000m),
                (today.Month(2), 100_000m),
                (today.Month(3), 100_000m),
            ]);
        (await factory.RevisionRowsAsync(tenant, revised.Id()))
            .Snapshot()
            .ShouldBe(rowsBefore.Snapshot());
    }

    [Fact]
    public async Task WinQuote_Recurring_MaxAmountTimes24_Persisted()
    {
        var (client, tenant, owner, customer) = await TenantAsync("En Büyük");
        var today = factory.Today();
        var sent = await client.SentAsync(
            owner,
            customer,
            "En büyük",
            today,
            today,
            "999.999.999.999,99"
        );

        await client.WinOkAsync(owner, sent, today, QuoteWinRequests.Recurring, 24);

        var job = (await factory.JobsForQuoteAsync(tenant, sent.Id())).Single();
        job.ContractAmount.ShouldBe(23_999_999_999_999.76m);
        job.Installments.ShouldBe(24);
        job.Lines.Count.ShouldBe(24);
        job.Lines.ShouldAllBe(l => l.Amount == 999_999_999_999.99m);
        job.Lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);
        var api = await client.JobOkAsync(owner, sent.Id());
        api.Text("contractAmount").ShouldBe("23999999999999.76");
        api.Text("monthlyAmount").ShouldBe("999999999999.99");
    }

    // Spec 0032 AC-3, Req 9: ay sayısı ve başlangıç dönemi sınırları sunucuda; 400 ve hiçbir şey yazılmaz.
    [Fact]
    public async Task WinQuote_Recurring_InvalidRequests_NothingWritten()
    {
        var (client, tenant, owner, customer) = await TenantAsync("Tekrarlı Sınır");
        var today = factory.Today();
        var sent = await client.SentAsync(owner, customer, "Sınır", today, today, "100,00");
        var before = await factory.TenantStateAsync(tenant);

        foreach (
            var (months, start, field, message) in new (int?, string, string, string)[]
            {
                (1, today.Month(), "installments", "Ay sayısı 2 ile 24 arasında olmalı."),
                (25, today.Month(), "installments", "Ay sayısı 2 ile 24 arasında olmalı."),
                (null, today.Month(), "installments", "Ay sayısı 2 ile 24 arasında olmalı."),
                (
                    12,
                    today.Month(-1),
                    "startPeriod",
                    "Başlangıç dönemi kazanma ayından önce olamaz."
                ),
                (
                    12,
                    today.Month(13),
                    "startPeriod",
                    "Başlangıç dönemi en fazla 12 ay ileri olabilir."
                ),
                (12, "", "startPeriod", "Başlangıç dönemini seçin."),
            }
        )
        {
            var body = QuoteWinRequests.WinBody(
                today,
                sent.Version(),
                QuoteWinRequests.Recurring,
                months,
                start
            );
            using var response = await client.WinQuoteAsync(owner, sent.Id(), body);
            (
                await response.ShouldBeProblemAsync(
                    HttpStatusCode.BadRequest,
                    "request.validation_failed"
                )
            )
                .FieldErrors()
                .ShouldBe(new[] { (field, message) });
            using var preview = await client.PreviewWinBodyAsync(
                owner,
                sent.Id(),
                QuoteWinRequests.PreviewBodyOf(body)
            );
            (
                await preview.ShouldBeProblemAsync(
                    HttpStatusCode.BadRequest,
                    "request.validation_failed"
                )
            )
                .FieldErrors()
                .ShouldBe(new[] { (field, message) });
            await factory.ShouldBeUnchangedAsync(client, owner, tenant, sent, before);
        }

        // Sınırlar: 2 ay, başlangıç +12 ay kabul.
        await client.WinOkAsync(owner, sent, today, QuoteWinRequests.Recurring, 2, today.Month(12));
        (await factory.JobsForQuoteAsync(tenant, sent.Id()))
            .Single()
            .Lines.Select(l => l.Period.ToString())
            .Order(StringComparer.Ordinal)
            .ShouldBe([today.Month(12), today.Month(13)]);
    }

    [Fact]
    public async Task WinQuote_Manual_LinesSortedPending()
    {
        var (client, tenant, owner, customer) = await TenantAsync("Elle");
        var today = factory.Today();
        var sent = await client.SentAsync(owner, customer, "Elle", today, today, "1.250.000,50");

        var won = await client.WinManualOkAsync(
            owner,
            sent,
            today,
            (today.Month(3), "875.000,35"),
            (today.Month(), "375.000,15")
        );

        won.Text("status").ShouldBe("won");
        var job = (await factory.JobsForQuoteAsync(tenant, sent.Id())).Single();
        job.Template.ShouldBe(AllocationTemplate.Manual);
        job.ContractAmount.ShouldBe(1_250_000.50m);
        job.Installments.ShouldBe(2);
        job.StartPeriod.ToString().ShouldBe(today.Month());
        // Ekleme sırası (Sequence) aynı milisaniyedeki UUIDv7'lerde belirsizdir (docs/conventions.md, Known traps);
        // kullanıcının gördüğü dönem sırası aşağıda API yanıtında doğrulanır.
        job.Lines.OrderBy(l => l.Period)
            .Select(l => (l.Period.ToString(), l.Amount, l.Status))
            .ShouldBe([
                (today.Month(), 375_000.15m, RevenueLineStatus.Pending),
                (today.Month(3), 875_000.35m, RevenueLineStatus.Pending),
            ]);
        var api = await client.JobOkAsync(owner, sent.Id());
        api.Text("template").ShouldBe("manual");
        api.GetProperty("installments").GetInt32().ShouldBe(2);
        api.Has("monthlyAmount").ShouldBeFalse();
        api.GetProperty("lines")
            .EnumerateArray()
            .Select(l => (l.Text("period"), l.Text("amount"), l.Text("status")))
            .ShouldBe([
                (today.Month(), "375000.15", "pending"),
                (today.Month(3), "875000.35", "pending"),
            ]);

        // Tutarın tamamı tek satırda, kazanma ayından +23 ayda kabul.
        var single = await client.SentAsync(owner, customer, "Tek", today, today, "1.000,00");
        await client.WinManualOkAsync(owner, single, today, (today.Month(23), "1.000,00"));
        (await factory.JobsForQuoteAsync(tenant, single.Id()))
            .Single()
            .Lines.Select(l => (l.Period.ToString(), l.Amount))
            .ShouldBe([(today.Month(23), 1_000m)]);
    }

    [Fact]
    public async Task WinPreview_Manual_DifferenceShown()
    {
        var (client, tenant, owner, customer) = await TenantAsync("Elle Önizleme");
        var today = factory.Today();
        var sent = await client.SentAsync(owner, customer, "Fark", today, today, "1.250.000,50");
        var before = await factory.TenantStateAsync(tenant);

        // Eksik: kalan ₺500.000,20.
        var remaining = await client.PreviewBodyOkAsync(
            owner,
            sent.Id(),
            QuoteWinRequests.ManualPreviewBody(
                today,
                (today.Month(3), "375.000,15"),
                (today.Month(), "375.000,15")
            )
        );
        remaining.Text("contractAmount").ShouldBe("1250000.50");
        remaining.Text("total").ShouldBe("750000.30");
        remaining.Text("difference").ShouldBe("500000.20");
        PreviewLines(remaining)
            .ShouldBe([(today.Month(), "375000.15"), (today.Month(3), "375000.15")]);
        remaining.FieldErrors().ShouldBe([("lines", string.Format(TotalRemaining, "500.000,20"))]);

        // Fazla: fazla ₺100.000,00 (fark eksi).
        var over = await client.PreviewBodyOkAsync(
            owner,
            sent.Id(),
            QuoteWinRequests.ManualPreviewBody(
                today,
                (today.Month(), "375.000,15"),
                (today.Month(3), "975.000,35")
            )
        );
        over.Text("total").ShouldBe("1350000.50");
        over.Text("difference").ShouldBe("-100000.00");
        over.FieldErrors()
            .ShouldBe([
                ("lines", "Satırların toplamı sözleşme tutarına eşit olmalı (fazla ₺100.000,00)."),
            ]);

        // Eşit: fark 0, hata yok.
        var equal = await client.PreviewBodyOkAsync(
            owner,
            sent.Id(),
            QuoteWinRequests.ManualPreviewBody(
                today,
                (today.Month(3), "875.000,35"),
                (today.Month(), "375.000,15")
            )
        );
        equal.Text("total").ShouldBe("1250000.50");
        equal.Text("difference").ShouldBe("0.00");
        equal.Has("errors").ShouldBeFalse();

        // Geçersiz tutar toplamda 0 sayılır; satır önizlemede yok, hata kendi alanında.
        var invalid = await client.PreviewBodyOkAsync(
            owner,
            sent.Id(),
            QuoteWinRequests.ManualPreviewBody(
                today,
                (today.Month(3), "875.000,35"),
                (today.Month(), "0,00")
            )
        );
        invalid.Text("total").ShouldBe("875000.35");
        invalid.Text("difference").ShouldBe("375000.15");
        PreviewLines(invalid).ShouldBe([(today.Month(3), "875000.35")]);
        invalid
            .FieldErrors()
            .ShouldBe([
                ("lines[1].amount", "Tutar en az ₺0,01 olmalı."),
                ("lines", string.Format(TotalRemaining, "375.000,15")),
            ]);

        await factory.ShouldBeUnchangedAsync(client, owner, tenant, sent, before);
    }

    [Theory]
    [InlineData("0,01", "kalan ₺0,01")]
    [InlineData("-0,01", "fazla ₺0,01")]
    public async Task WinQuote_Manual_TotalMismatch_NothingWritten(string shift, string detail)
    {
        var (client, tenant, owner, customer) = await TenantAsync($"Elle Toplam {shift}");
        var today = factory.Today();
        var sent = await client.SentAsync(owner, customer, "Toplam", today, today, "1.000,00");
        var before = await factory.TenantStateAsync(tenant);
        var second = shift == "0,01" ? "499,99" : "500,01";
        var expected = new[]
        {
            ("lines", $"Satırların toplamı sözleşme tutarına eşit olmalı ({detail})."),
        };

        using var response = await client.WinQuoteAsync(
            owner,
            sent.Id(),
            QuoteWinRequests.ManualBody(
                today,
                sent.Version(),
                (today.Month(), "500,00"),
                (today.Month(1), second)
            )
        );

        (
            await response.ShouldBeProblemAsync(
                HttpStatusCode.BadRequest,
                "request.validation_failed"
            )
        )
            .FieldErrors()
            .ShouldBe(expected);
        await factory.ShouldBeUnchangedAsync(client, owner, tenant, sent, before);
        (
            await client.PreviewBodyOkAsync(
                owner,
                sent.Id(),
                QuoteWinRequests.ManualPreviewBody(
                    today,
                    (today.Month(), "500,00"),
                    (today.Month(1), second)
                )
            )
        )
            .FieldErrors()
            .ShouldBe(expected);
    }

    [Theory]
    [InlineData("three-decimals")]
    [InlineData("twenty-five-lines")]
    [InlineData("zero-lines")]
    [InlineData("no-lines")]
    [InlineData("duplicate-period")]
    [InlineData("empty-period")]
    [InlineData("before-win-month")]
    [InlineData("too-far-ahead")]
    [InlineData("zero-amount")]
    [InlineData("negative-amount")]
    [InlineData("empty-amount")]
    [InlineData("bad-format")]
    [InlineData("null-line")]
    [InlineData("far-too-many-lines")]
    public async Task WinQuote_Manual_InvalidRequests_NothingWritten(string invalid)
    {
        var (client, tenant, owner, customer) = await TenantAsync($"Elle Geçersiz {invalid}");
        var today = factory.Today();
        var sent = await client.SentAsync(owner, customer, "Geçersiz", today, today, "1.000,00");
        var before = await factory.TenantStateAsync(tenant);
        const string count = "En az 1, en fazla 24 satır girilebilir.";
        const string minimum = "Tutar en az ₺0,01 olmalı.";
        ((string Period, string Amount)[] Lines, (string Field, string Message)[] Expected) data =
            invalid switch
            {
                "three-decimals" => (
                    new[] { (today.Month(), "500,005"), (today.Month(1), "500,00") },
                    new[]
                    {
                        ("lines[0].amount", "Tutar en çok 2 ondalık olabilir."),
                        ("lines", string.Format(TotalRemaining, "500,00")),
                    }
                ),
                "twenty-five-lines" => (
                    [.. Enumerable.Range(0, 25).Select(i => (today.Month(i), "40,00"))],
                    new[]
                    {
                        ("lines", count),
                        (
                            "lines[24].period",
                            "Dönem kazanma ayından en fazla 23 ay ileri olabilir."
                        ),
                    }
                ),
                "zero-lines" or "no-lines" => (Array.Empty<(string, string)>(), [("lines", count)]),
                "duplicate-period" => (
                    [(today.Month(1), "500,00"), (today.Month(1), "500,00")],
                    [
                        ("lines[0].period", "Her dönem bir kez kullanılabilir."),
                        ("lines[1].period", "Her dönem bir kez kullanılabilir."),
                    ]
                ),
                "empty-period" => (
                    [(today.Month(), "500,00"), ("", "500,00")],
                    [("lines[1].period", "Dönem seçin.")]
                ),
                "before-win-month" => (
                    [(today.Month(-1), "1.000,00")],
                    [("lines[0].period", "Dönem kazanma ayından önce olamaz.")]
                ),
                "too-far-ahead" => (
                    [(today.Month(24), "1.000,00")],
                    [("lines[0].period", "Dönem kazanma ayından en fazla 23 ay ileri olabilir.")]
                ),
                "zero-amount" => (
                    [(today.Month(), "0,00"), (today.Month(1), "1.000,00")],
                    [("lines[0].amount", minimum)]
                ),
                "negative-amount" => (
                    [(today.Month(), "-5,00"), (today.Month(1), "1.000,00")],
                    [("lines[0].amount", minimum)]
                ),
                "empty-amount" => (
                    [(today.Month(), ""), (today.Month(1), "1.000,00")],
                    [("lines[0].amount", minimum)]
                ),
                "bad-format" => (
                    [(today.Month(), "1,000.00")],
                    new[]
                    {
                        ("lines[0].amount", "Tutarı 1.250.000,50 biçiminde girin."),
                        ("lines", string.Format(TotalRemaining, "1.000,00")),
                    }
                ),
                // Review round 1 L-1: null öğe boş satır gibi alan hatasına düşer (500 değil).
                "null-line" => (
                    [(today.Month(), "1.000,00"), (today.Month(1), "1,00")],
                    new[] { ("lines[1].period", "Dönem seçin."), ("lines[1].amount", minimum) }
                ),
                // Review round 1 L-2: sınırın belirgin üstünde yalnız sayı hatası, satır hatası yansıtılmaz.
                "far-too-many-lines" => (
                    [.. Enumerable.Range(0, 101).Select(i => ("", "x"))],
                    [("lines", count)]
                ),
                _ => throw new ArgumentOutOfRangeException(nameof(invalid)),
            };
        var (lines, expected) = data;
        var body = QuoteWinRequests.ManualBody(today, sent.Version(), lines);
        if (invalid == "no-lines")
        {
            body.Remove("lines");
        }

        if (invalid == "null-line")
        {
            var entered = (List<Dictionary<string, string>>)body["lines"]!;
            body["lines"] = new object?[] { entered[0], null };
        }

        using var response = await client.WinQuoteAsync(owner, sent.Id(), body);

        (
            await response.ShouldBeProblemAsync(
                HttpStatusCode.BadRequest,
                "request.validation_failed"
            )
        )
            .FieldErrors()
            .ShouldBe(expected);
        await factory.ShouldBeUnchangedAsync(client, owner, tenant, sent, before);

        // Önizleme aynı hataları 200 ile döner (plan R3).
        (await client.PreviewBodyOkAsync(owner, sent.Id(), QuoteWinRequests.PreviewBodyOf(body)))
            .FieldErrors()
            .ShouldBe(expected);
    }

    [Fact]
    public async Task WinQuote_NewTemplates_EventRow()
    {
        var (client, tenant, owner, customer) = await TenantAsync("Yeni Şablon Olay");
        var today = factory.Today();
        var recurring = await client.SentAsync(owner, customer, "Olay T", today, today, "45.000");
        var manual = await client.SentAsync(owner, customer, "Olay E", today, today, "1.000,00");

        await client.WinOkAsync(owner, recurring, today, QuoteWinRequests.Recurring, 12);
        await client.WinManualOkAsync(
            owner,
            manual,
            today,
            (today.Month(2), "600,00"),
            (today.Month(), "400,00")
        );

        foreach (
            var (quote, number, template, installments, code) in new[]
            {
                (recurring, "İŞ-001", AllocationTemplate.Recurring, 12, "recurring"),
                (manual, "İŞ-002", AllocationTemplate.Manual, 2, "manual"),
            }
        )
        {
            var won = (await factory.EventsAsync(tenant, quote.Id())).Last();
            won.Type.ShouldBe(EventLogType.Won);
            won.JobNumber.ShouldBe(number);
            won.AllocationTemplate.ShouldBe(template);
            won.Installments.ShouldBe(installments);
            won.Date.ShouldBe(today);

            var history = await client.HistoryOkAsync(owner, quote.Id());
            history[^1].Text("type").ShouldBe("won");
            history[^1].Text("jobNumber").ShouldBe(number);
            history[^1].Text("template").ShouldBe(code);
            history[^1].GetProperty("installments").GetInt32().ShouldBe(installments);
        }
    }

    [Fact]
    public async Task GetJobForQuote_Recurring_MonthlyAmount()
    {
        var (client, _, owner, customer) = await TenantAsync("Aylık Bedel");
        var today = factory.Today();
        var recurring = await client.SentAsync(owner, customer, "Aylık", today, today, "45.000");
        var oneTime = await client.SentAsync(owner, customer, "Tek", today, today, "45.000");
        await client.WinOkAsync(owner, recurring, today, QuoteWinRequests.Recurring, 12);
        await client.WinOkAsync(owner, oneTime, today);

        var job = await client.JobOkAsync(owner, recurring.Id());
        job.Text("template").ShouldBe("recurring");
        job.GetProperty("installments").GetInt32().ShouldBe(12);
        job.Text("contractAmount").ShouldBe("540000.00");
        job.Text("monthlyAmount").ShouldBe("45000.00");
        job.Text("startPeriod").ShouldBe(today.Month());

        // Kısmi tahsilat satırı böler; aylık bedel satırlardan okunmaz, değişmez (plan R6).
        var first = job.GetProperty("lines")[0];
        await client.CollectOkAsync(owner, first.Id(), "20.000,00", today);
        var split = await client.JobOkAsync(owner, recurring.Id());
        split.GetProperty("lines").GetArrayLength().ShouldBe(13);
        split.Text("monthlyAmount").ShouldBe("45000.00");
        split.GetProperty("installments").GetInt32().ShouldBe(12);

        // Diğer şablonlarda aylık bedel yazılmaz; tüm roller okur.
        (await client.JobOkAsync(owner, oneTime.Id())).Has("monthlyAmount").ShouldBeFalse();
    }

    [Theory]
    [InlineData("finance")]
    [InlineData("viewer")]
    public async Task WinQuote_NewTemplates_FinanceViewer_Forbidden(string role)
    {
        var (client, tenant, owner, customer) = await TenantAsync($"Yeni Şablon Rol {role}");
        var user = await factory.AddUserAsync(
            tenant,
            $"Rol {role}",
            role == "finance" ? UserRole.Finance : UserRole.Viewer
        );
        var session = await client.TokenForAsync(factory, user);
        var today = factory.Today();
        var sent = await client.SentAsync(owner, customer, "Rol", today, today, "1.000,00");
        var before = await factory.TenantStateAsync(tenant);

        foreach (var body in NewTemplateBodies(today, sent))
        {
            using var response = await client.WinQuoteAsync(session, sent.Id(), body);
            await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
            using var preview = await client.PreviewWinBodyAsync(
                session,
                sent.Id(),
                QuoteWinRequests.PreviewBodyOf(body)
            );
            await preview.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "auth.forbidden");
            await factory.ShouldBeUnchangedAsync(client, owner, tenant, sent, before);
        }

        // Satış kazanır.
        var sales = await factory.AddUserAsync(tenant, "Satış", UserRole.Sales);
        var salesSession = await client.TokenForAsync(factory, sales);
        await client.WinManualOkAsync(salesSession, sent, today, (today.Month(), "1.000,00"));
    }

    [Fact]
    public async Task WinQuote_NewTemplates_OtherTenant_NotFound()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenantB = await client.TokenForAsync(factory, factory.TenantB);
        var bCustomer = await client.CreateCustomerIdAsync(tenantB, $"Gizli B Yeni {token}");
        var today = factory.Today();
        var bSent = await client.SentAsync(tenantB, bCustomer, $"Gizli B {token}", today, today);
        var bBefore = await factory.TenantStateAsync(factory.TenantB);
        var aBefore = await factory.TenantStateAsync(factory.TenantA);
        var tenantA = await client.TokenForAsync(factory, factory.TenantA);
        var notFound = await (
            await client.GetJobAsync(tenantA, Guid.CreateVersion7())
        ).NotFoundBodyAsync();

        foreach (var id in new[] { bSent.Id(), Guid.CreateVersion7() })
        {
            foreach (var body in NewTemplateBodies(today, bSent))
            {
                (
                    await (await client.WinQuoteAsync(tenantA, id, body)).NotFoundBodyAsync()
                ).ShouldBe(notFound);
                (
                    await (
                        await client.PreviewWinBodyAsync(
                            tenantA,
                            id,
                            QuoteWinRequests.PreviewBodyOf(body)
                        )
                    ).NotFoundBodyAsync()
                ).ShouldBe(notFound);
            }
        }

        await factory.ShouldBeUnchangedAsync(client, tenantB, factory.TenantB, bSent, bBefore);
        (await factory.TenantStateAsync(factory.TenantA)).ShouldBe(aBefore);
    }

    [Fact]
    public async Task WinPreview_Post_Anonymous_Unauthorized()
    {
        var (client, tenant, owner, customer) = await TenantAsync("Oturumsuz Önizleme");
        var today = factory.Today();
        var sent = await client.SentAsync(owner, customer, "Oturumsuz", today, today, "1.000,00");
        var before = await factory.TenantStateAsync(tenant);

        foreach (var session in new string?[] { null, "gecersiz.token.degeri" })
        {
            foreach (var body in NewTemplateBodies(today, sent))
            {
                using var preview = await client.PreviewWinBodyAsync(
                    session,
                    sent.Id(),
                    QuoteWinRequests.PreviewBodyOf(body)
                );
                await preview.ShouldBeProblemAsync(
                    HttpStatusCode.Unauthorized,
                    "auth.unauthenticated"
                );
                using var win = await client.WinQuoteAsync(session, sent.Id(), body);
                await win.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, "auth.unauthenticated");
            }
        }

        // Eski GET ucu yok (plan R2).
        using var get = await client.SendAsync(
            HttpMethod.Get,
            $"{QuoteRequests.BasePath}/{sent.Id()}/win-preview?date={today.Iso()}&template=one_time",
            owner
        );
        get.StatusCode.ShouldBe(HttpStatusCode.MethodNotAllowed);
        await factory.ShouldBeUnchangedAsync(client, owner, tenant, sent, before);
    }

    /// <summary>Geçerli aylık tekrarlı ve elle kazanma gövdeleri (₺1.000,00 teklif için).</summary>
    private static Dictionary<string, object?>[] NewTemplateBodies(
        DateOnly today,
        JsonElement quote
    ) =>
        [
            QuoteWinRequests.WinBody(today, quote.Version(), QuoteWinRequests.Recurring, 12),
            QuoteWinRequests.ManualBody(
                today,
                quote.Version(),
                (today.Month(1), "600,00"),
                (today.Month(), "400,00")
            ),
        ];

    private static (string Period, string Amount)[] PreviewLines(JsonElement preview) =>
        [
            .. preview
                .GetProperty("lines")
                .EnumerateArray()
                .Select(l => (l.Text("period"), l.Text("amount"))),
        ];

    private async Task<(
        HttpClient Client,
        TestTenant Tenant,
        string Owner,
        Guid Customer
    )> TenantAsync(string name)
    {
        var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"{name} {token}", UserRole.Owner);
        var owner = await client.TokenForAsync(factory, tenant);
        var customer = await client.CreateCustomerIdAsync(owner, $"{name} {token}");
        return (client, tenant, owner, customer);
    }
}
