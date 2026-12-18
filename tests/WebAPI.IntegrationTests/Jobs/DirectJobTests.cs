using System.Net;
using System.Reflection;
using System.Text.Json;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Customers;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.Persistence.Interceptors;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using CompanyScorecard.WebAPI.IntegrationTests.Scorecard;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace CompanyScorecard.WebAPI.IntegrationTests.Jobs;

/// <summary>
/// Spec 0036 — teklifsiz doğrudan sözleşme ile iş açma: AC-1 (eşit taksit, üç rol, teklif yazılmaz), AC-2 (beş şablon,
/// en büyük tutar × 24), AC-3 (sözleşme tarihi ve dönem sınırları; "sözleşme ayı" mesajları, kazanma metinleri aynen),
/// AC-4 (adım 1 sunucu doğrulaması, önizleme hiçbir şey yazmaz), AC-5 (hep-ya-hiç, eşzamanlı numara, kazanmayla ortak
/// sayaç), AC-6 (olay kaydı, salt ekleme, geçmiş ay işareti yok), AC-7 (satır paneli, arama), AC-8 (zincir: tahsilat,
/// bölme, GECİKTİ, tahsilat alt sınırı, karne, teklif hattı; sunucu iptali — plan R3). Tarih örnekleri (bugün
/// 17.12.2026) paylaşılan saati değiştirmeden, aynı veritabanında kendi saatiyle çalışan uygulamayla
/// (<see cref="CollectionRequests.AtInstant"/>) sınanır.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class DirectJobTests(ApiFactory factory)
{
    private const string Equal = QuoteWinRequests.Equal;
    private const string OneTime = QuoteWinRequests.OneTime;
    private const string Recurring = QuoteWinRequests.Recurring;
    private const string OpenEnded = "recurring_open_ended";
    private const string Validation = "request.validation_failed";

    // Kurumun bugünü 17.12.2026 (Europe/Istanbul).
    private static readonly DateTimeOffset December17 = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today17 = new(2026, 12, 17);
    private static readonly DateOnly ContractDate = new(2026, 12, 15);

    [Fact]
    public async Task CreateDirectJob_EqualInstallments_OpensJob()
    {
        await using var app = factory.AtInstant(December17);
        using var client = app.CreateClient();
        var setup = await SetupAsync(client, "Eşit Taksit");
        var before = await factory.TenantStateAsync(setup.Tenant);

        var created = await client.CreateDirectJobOkAsync(
            setup.Finance,
            JobRequests.DirectJobBody(
                setup.Customer,
                "Kompresör bakım sözleşmesi 2027",
                ContractDate,
                "360.000,00",
                Equal,
                4,
                "2027-01"
            )
        );

        created.Text("number").ShouldBe("İŞ-001");
        var job = await factory.StoredJobWithLinesAsync(setup.Tenant, created.JobId());
        job.Status.ShouldBe(JobStatus.Active);
        job.QuoteId.ShouldBeNull();
        job.Subject.ShouldBe("Kompresör bakım sözleşmesi 2027");
        job.CustomerId.ShouldBe(setup.Customer);
        job.WonDate.ShouldBe(ContractDate);
        job.ContractAmount.ShouldBe(360_000m);
        job.Template.ShouldBe(AllocationTemplate.EqualInstallments);
        job.Installments.ShouldBe(4);
        var lines = job.Lines.OrderBy(l => l.Period).ToList();
        lines
            .Select(l => (l.Period.ToString(), l.Amount, l.Status))
            .ShouldBe([
                ("2027-01", 90_000m, RevenueLineStatus.Pending),
                ("2027-02", 90_000m, RevenueLineStatus.Pending),
                ("2027-03", 90_000m, RevenueLineStatus.Pending),
                ("2027-04", 90_000m, RevenueLineStatus.Pending),
            ]);
        created.GetProperty("firstLineId").GetGuid().ShouldBe(lines[0].Id);
        await factory.ShouldKeepContractSumAsync(setup.Tenant, job.Id);
        (await factory.TenantStateAsync(setup.Tenant)).ShouldBe(
            (before.Jobs + 1, before.Lines + 4, before.Events + 1, (int?)1)
        );
    }

    [Fact]
    public async Task CreateDirectJob_OwnerAndSales_Allowed()
    {
        await using var app = factory.AtInstant(December17);
        using var client = app.CreateClient();
        var setup = await SetupAsync(client, "Sahip Satış");
        var sales = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(setup.Tenant, "Satış Doğrudan", UserRole.Sales)
        );

        var numbers = new List<string>();
        foreach (var session in new[] { setup.Owner, sales })
        {
            var created = await client.CreateDirectJobOkAsync(
                session,
                JobRequests.DirectJobBody(
                    setup.Customer,
                    "Kompresör bakım sözleşmesi 2027",
                    ContractDate,
                    "360.000,00",
                    Equal,
                    4,
                    "2027-01"
                )
            );
            numbers.Add(created.Text("number"));
            var job = await factory.StoredJobWithLinesAsync(setup.Tenant, created.JobId());
            job.ContractAmount.ShouldBe(360_000m);
            job.QuoteId.ShouldBeNull();
            job.Lines.OrderBy(l => l.Period)
                .Select(l => (l.Period.ToString(), l.Amount))
                .ShouldBe([
                    ("2027-01", 90_000m),
                    ("2027-02", 90_000m),
                    ("2027-03", 90_000m),
                    ("2027-04", 90_000m),
                ]);
        }

        numbers.ShouldBe(["İŞ-001", "İŞ-002"]);
    }

    [Fact]
    public async Task CreateDirectJob_NoQuoteWritten()
    {
        using var client = factory.CreateClient();
        var setup = await SetupAsync(client, "Teklif Yok");
        var today = factory.Today();
        await client.SentAsync(setup.Owner, setup.Customer, "Açık teklif", today, today);
        var quotesBefore = await factory.QuoteStateAsync(setup.Tenant);
        var listBefore = (await client.ListQuotesOkAsync(setup.Owner)).GetRawText();

        await client.CreateDirectJobOkAsync(
            setup.Finance,
            JobRequests.DirectJobBody(setup.Customer, "Doğrudan", today, "1.000,00")
        );

        (await factory.QuoteStateAsync(setup.Tenant)).ShouldBe(quotesBefore);
        (await client.ListQuotesOkAsync(setup.Owner)).GetRawText().ShouldBe(listBefore);
    }

    [Fact]
    public async Task CreateDirectJob_AllTemplates_Lines()
    {
        using var client = factory.CreateClient();
        var setup = await SetupAsync(client, "Şablonlar");
        var today = factory.Today();
        var month = Period.FromDate(today);
        string M(int add) => month.AddMonths(add).ToString();

        var cases = new (
            Dictionary<string, object?> Body,
            (string, decimal)[] Lines,
            decimal Contract
        )[]
        {
            (
                JobRequests.DirectJobBody(
                    setup.Customer,
                    "Tek",
                    today,
                    "1.250.000,50",
                    OneTime,
                    null,
                    M(1)
                ),
                [(M(1), 1_250_000.50m)],
                1_250_000.50m
            ),
            (
                JobRequests.DirectJobBody(setup.Customer, "Eşit", today, "200,00", Equal, 3),
                [(M(0), 66.67m), (M(1), 66.67m), (M(2), 66.66m)],
                200m
            ),
            (
                JobRequests.DirectJobBody(
                    setup.Customer,
                    "Aylık",
                    today,
                    "45.000,00",
                    Recurring,
                    12
                ),
                [.. Enumerable.Range(0, 12).Select(i => (M(i), 45_000m))],
                540_000m
            ),
            (
                JobRequests.DirectJobBody(
                    setup.Customer,
                    "Süresiz",
                    today,
                    "45.000,00",
                    OpenEnded,
                    null
                ),
                [.. Enumerable.Range(0, 12).Select(i => (M(i), 45_000m))],
                540_000m
            ),
            (
                JobRequests.DirectManualBody(
                    setup.Customer,
                    "Elle",
                    today,
                    "750.000,20",
                    (M(3), "500.000,20"),
                    (M(0), "250.000,00")
                ),
                [(M(0), 250_000m), (M(3), 500_000.20m)],
                750_000.20m
            ),
        };

        foreach (var (body, expected, contract) in cases)
        {
            var preview = await client.PreviewDirectJobOkAsync(
                setup.Owner,
                JobRequests.DirectPreviewBodyOf(body)
            );
            preview.Text("contractAmount").ShouldBe(JobRequests.Invariant(contract));
            preview.Has("errors").ShouldBeFalse();
            preview
                .GetProperty("lines")
                .EnumerateArray()
                .Select(l => (l.Text("period"), l.Text("amount")))
                .ShouldBe(expected.Select(e => (e.Item1, JobRequests.Invariant(e.Item2))));

            var created = await client.CreateDirectJobOkAsync(setup.Owner, body);
            var job = await factory.StoredJobWithLinesAsync(setup.Tenant, created.JobId());
            var lines = job.Lines.OrderBy(l => l.Period).ToList();
            lines.Select(l => (l.Period.ToString(), l.Amount)).ShouldBe(expected);
            job.ContractAmount.ShouldBe(contract);
            lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);
            created.GetProperty("firstLineId").GetGuid().ShouldBe(lines[0].Id);
            if (job.Template == AllocationTemplate.RecurringOpenEnded)
            {
                job.MonthlyAmount.ShouldBe(45_000m);
            }
        }
    }

    [Fact]
    public async Task CreateDirectJob_OpenEnded_TwoYearsBack_ThirtySixLines()
    {
        // Spec Req 5 (öz-eleştiri G4; review round 1 I-2): 24 ay geride başlayan süresiz iş, başlangıçtan bu ay + 11'e
        // kadar 36 satır; geçmiş satırlar GECİKTİ hesaplanır, Σ = sözleşme.
        await using var app = factory.AtInstant(December17);
        using var client = app.CreateClient();
        var setup = await SetupAsync(client, "İki Yıl");
        var date = new DateOnly(2024, 12, 17);
        var body = JobRequests.DirectJobBody(
            setup.Customer,
            "Süresiz iki yıl",
            date,
            "1.000,00",
            OpenEnded,
            null,
            "2024-12"
        );

        var preview = await client.PreviewDirectJobOkAsync(
            setup.Owner,
            JobRequests.DirectPreviewBodyOf(body)
        );
        preview.GetProperty("lines").GetArrayLength().ShouldBe(36);
        preview.Text("contractAmount").ShouldBe("36000.00");

        var created = await client.CreateDirectJobOkAsync(setup.Owner, body);
        var job = await factory.StoredJobWithLinesAsync(setup.Tenant, created.JobId());
        var lines = job.Lines.OrderBy(l => l.Period).ToList();
        lines.Count.ShouldBe(36);
        lines[0].Period.ToString().ShouldBe("2024-12");
        lines[^1].Period.ToString().ShouldBe("2027-11");
        lines.ShouldAllBe(l => l.Amount == 1_000m);
        job.Installments.ShouldBe(36);
        job.ContractAmount.ShouldBe(36_000m);
        await factory.ShouldKeepContractSumAsync(setup.Tenant, job.Id);

        (await client.LineOkAsync(setup.Owner, lines[0].Id)).Text("status").ShouldBe("overdue");
        (await client.LineOkAsync(setup.Owner, lines[24].Id)).Text("status").ShouldBe("pending");
    }

    [Fact]
    public async Task CreateDirectJob_MaxAmountTimes24_Stored()
    {
        using var client = factory.CreateClient();
        var setup = await SetupAsync(client, "En Büyük");
        var body = JobRequests.DirectJobBody(
            setup.Customer,
            "En büyük",
            factory.Today(),
            "999.999.999.999,99",
            Recurring,
            24
        );

        var preview = await client.PreviewDirectJobOkAsync(
            setup.Owner,
            JobRequests.DirectPreviewBodyOf(body)
        );
        preview.Text("contractAmount").ShouldBe("23999999999999.76");

        var created = await client.CreateDirectJobOkAsync(setup.Owner, body);
        var job = await factory.StoredJobWithLinesAsync(setup.Tenant, created.JobId());
        job.ContractAmount.ShouldBe(23_999_999_999_999.76m);
        job.Lines.Count.ShouldBe(24);
        job.Lines.ShouldAllBe(l => l.Amount == 999_999_999_999.99m);
        await factory.ShouldKeepContractSumAsync(setup.Tenant, job.Id);
    }

    [Fact]
    public async Task CreateDirectJob_MidnightBetweenValidationAndHandler_BadRequest()
    {
        // Review round 1 I-5: doğrulayıcı 17.12'yi, handler (müşteri okunduktan sonra) 18.12'yi görür. Alt sınır
        // tarihli (17.12.2024) istek 500 değil alan hatasıyla (400) reddedilir ve hiçbir şey yazılmaz.
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 17, 20, 0, 0, TimeSpan.Zero));
        var gate = new MidnightGate(clock);
        await using var app = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
                var original = services.Last(d => d.ServiceType == typeof(ICustomerRepository));
                services.Remove(original);
                services.AddScoped<ICustomerRepository>(provider => new MidnightCustomerRepository(
                    (ICustomerRepository)
                        ActivatorUtilities.CreateInstance(provider, original.ImplementationType!),
                    gate
                ));
            })
        );
        using var client = app.CreateClient();
        var setup = await SetupAsync(client, "Gece Yarısı");
        var before = await factory.TenantStateAsync(setup.Tenant);

        gate.Armed = true;
        using var response = await client.CreateDirectJobAsync(
            setup.Owner,
            JobRequests.DirectJobBody(
                setup.Customer,
                "Gece",
                new DateOnly(2024, 12, 17),
                "1.000,00"
            )
        );

        gate.Crossed.ShouldBeTrue();
        (await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, Validation))
            .FieldErrors()
            .ShouldBe([("date", "Sözleşme tarihi en fazla 24 ay geriye gidebilir.")]);
        (await factory.TenantStateAsync(setup.Tenant)).ShouldBe(before);
    }

    [Fact]
    public async Task CreateDirectJob_DateAndPeriodBounds()
    {
        await using var app = factory.AtInstant(December17);
        using var client = app.CreateClient();
        var setup = await SetupAsync(client, "Sınırlar");

        // Sözleşme tarihi: bugün ve 24 ay öncesi kabul; yarın ve bir gün daha eski red.
        foreach (var date in new[] { Today17, new DateOnly(2024, 12, 17) })
        {
            var created = await client.CreateDirectJobOkAsync(
                setup.Owner,
                JobRequests.DirectJobBody(setup.Customer, "Tarih", date, "1.000,00")
            );
            (await factory.StoredJobAsync(setup.Tenant, created.JobId())).WonDate.ShouldBe(date);
        }

        await RejectedAsync(
            client,
            setup,
            JobRequests.DirectJobBody(
                setup.Customer,
                "Tarih",
                new DateOnly(2026, 12, 18),
                "1.000,00",
                OneTime,
                null,
                "2026-12"
            ),
            ("date", "Sözleşme tarihi bugünden ileri olamaz.")
        );
        await RejectedAsync(
            client,
            setup,
            JobRequests.DirectJobBody(
                setup.Customer,
                "Tarih",
                new DateOnly(2024, 12, 16),
                "1.000,00",
                OneTime,
                null,
                "2024-12"
            ),
            ("date", "Sözleşme tarihi en fazla 24 ay geriye gidebilir.")
        );

        // Başlangıç dönemi: sözleşme ayı ve +12 kabul; −1 ve +13 red.
        foreach (var start in new[] { "2026-12", "2027-12" })
        {
            await client.CreateDirectJobOkAsync(
                setup.Owner,
                JobRequests.DirectJobBody(
                    setup.Customer,
                    "Başlangıç",
                    ContractDate,
                    "1.000,00",
                    OneTime,
                    null,
                    start
                )
            );
        }

        await RejectedAsync(
            client,
            setup,
            JobRequests.DirectJobBody(
                setup.Customer,
                "Başlangıç",
                ContractDate,
                "1.000,00",
                OneTime,
                null,
                "2026-11"
            ),
            ("startPeriod", "Başlangıç dönemi sözleşme ayından önce olamaz.")
        );
        await RejectedAsync(
            client,
            setup,
            JobRequests.DirectJobBody(
                setup.Customer,
                "Başlangıç",
                ContractDate,
                "1.000,00",
                OneTime,
                null,
                "2028-01"
            ),
            ("startPeriod", "Başlangıç dönemi en fazla 12 ay ileri olabilir.")
        );

        // Elle dönem: sözleşme ayı ve +23 kabul; −1 ve +24 red.
        var accepted = await client.CreateDirectJobOkAsync(
            setup.Owner,
            JobRequests.DirectManualBody(
                setup.Customer,
                "Elle",
                ContractDate,
                "2,00",
                ("2026-12", "1,00"),
                ("2028-11", "1,00")
            )
        );
        (await factory.StoredJobWithLinesAsync(setup.Tenant, accepted.JobId()))
            .Lines.Select(l => l.Period.ToString())
            .Order(StringComparer.Ordinal)
            .ShouldBe(["2026-12", "2028-11"]);

        await RejectedAsync(
            client,
            setup,
            JobRequests.DirectManualBody(
                setup.Customer,
                "Elle",
                ContractDate,
                "2,00",
                ("2026-11", "1,00"),
                ("2028-12", "1,00")
            ),
            ("lines[0].period", "Dönem sözleşme ayından önce olamaz."),
            ("lines[1].period", "Dönem sözleşme ayından en fazla 23 ay ileri olabilir.")
        );
    }

    [Fact]
    public async Task CreateDirectJob_ContractMonthMessages()
    {
        await using var app = factory.AtInstant(December17);
        using var client = app.CreateClient();
        var setup = await SetupAsync(client, "Çapa Mesajları");

        // Teklifsiz iş: önizleme ve açılış "sözleşme ayı" der.
        var start = JobRequests.DirectJobBody(
            setup.Customer,
            "Çapa",
            ContractDate,
            "3.000,00",
            Equal,
            3,
            "2026-11"
        );
        using (
            var response = await client.PreviewDirectJobAsync(
                setup.Owner,
                JobRequests.DirectPreviewBodyOf(start)
            )
        )
        {
            (await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, Validation))
                .FieldErrors()
                .ShouldBe([("startPeriod", "Başlangıç dönemi sözleşme ayından önce olamaz.")]);
        }

        var manual = JobRequests.DirectManualBody(
            setup.Customer,
            "Çapa",
            ContractDate,
            "2,00",
            ("2026-11", "1,00"),
            ("2028-12", "1,00")
        );
        var preview = await client.PreviewDirectJobOkAsync(
            setup.Owner,
            JobRequests.DirectPreviewBodyOf(manual)
        );
        var errors = preview.GetProperty("errors");
        errors
            .EnumerateObject()
            .SelectMany(e => e.Value.EnumerateArray().Select(m => (e.Name, m.GetString()!)))
            .ShouldBe(
                [
                    ("lines[0].period", "Dönem sözleşme ayından önce olamaz."),
                    ("lines[1].period", "Dönem sözleşme ayından en fazla 23 ay ileri olabilir."),
                ],
                ignoreOrder: true
            );
        using (var response = await client.CreateDirectJobAsync(setup.Owner, manual))
        {
            (await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, Validation))
                .FieldErrors()
                .ShouldBe(
                    [
                        ("lines[0].period", "Dönem sözleşme ayından önce olamaz."),
                        (
                            "lines[1].period",
                            "Dönem sözleşme ayından en fazla 23 ay ileri olabilir."
                        ),
                    ],
                    ignoreOrder: true
                );
        }

        // Kazanma metinleri aynen kalır (R4/çapa: WinMonth).
        var sent = await client.SentAsync(setup.Owner, setup.Customer, "Kazanma", Today17, Today17);
        using (
            var response = await client.PreviewWinAsync(
                setup.Owner,
                sent.Id(),
                Today17,
                Equal,
                3,
                "2026-11"
            )
        )
        {
            (await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, Validation))
                .FieldErrors()
                .ShouldBe([("startPeriod", "Başlangıç dönemi kazanma ayından önce olamaz.")]);
        }

        var winManual = await client.PreviewBodyOkAsync(
            setup.Owner,
            sent.Id(),
            QuoteWinRequests.ManualPreviewBody(
                Today17,
                ("2026-11", "500,00"),
                ("2028-12", "500,00")
            )
        );
        winManual
            .GetProperty("errors")
            .EnumerateObject()
            .SelectMany(e => e.Value.EnumerateArray().Select(m => (e.Name, m.GetString()!)))
            .ShouldBe(
                [
                    ("lines[0].period", "Dönem kazanma ayından önce olamaz."),
                    ("lines[1].period", "Dönem kazanma ayından en fazla 23 ay ileri olabilir."),
                ],
                ignoreOrder: true
            );
    }

    [Fact]
    public async Task CreateDirectJob_StepOneValidation()
    {
        using var client = factory.CreateClient();
        var setup = await SetupAsync(client, "Adım Bir");
        var today = factory.Today();
        var before = await factory.TenantStateAsync(setup.Tenant);

        // Müşteri, konu, tutar birlikte: her alan kendi mesajıyla.
        using (
            var response = await client.CreateDirectJobAsync(
                setup.Owner,
                JobRequests.DirectJobBody(Guid.Empty, "   ", today, "0,00")
            )
        )
        {
            (await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, Validation))
                .FieldErrors()
                .ShouldBe(
                    [
                        ("customerId", "Müşteri seçin."),
                        ("subject", "Konu zorunludur."),
                        ("amount", "Tutar 0'dan büyük olmalı."),
                    ],
                    ignoreOrder: true
                );
        }

        foreach (var subject in new[] { "", new string('k', 201) })
        {
            using var response = await client.CreateDirectJobAsync(
                setup.Owner,
                JobRequests.DirectJobBody(setup.Customer, subject, today, "1.000,00")
            );
            (await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, Validation))
                .FieldErrors()
                .ShouldBe([
                    (
                        "subject",
                        subject.Length == 0
                            ? "Konu zorunludur."
                            : "Konu en çok 200 karakter olabilir."
                    ),
                ]);
        }

        // Tutar: teklif tutarıyla aynı kurallar ve mesajlar ("abc": biçim dalı; review round 1 I-3).
        foreach (
            var amount in new[] { "", "0,00", "-5,00", "1,234", "1.000.000.000.000,00", "abc" }
        )
        {
            using var direct = await client.CreateDirectJobAsync(
                setup.Owner,
                JobRequests.DirectJobBody(setup.Customer, "Tutar", today, amount)
            );
            var directErrors = (
                await direct.ShouldBeProblemAsync(HttpStatusCode.BadRequest, Validation)
            ).FieldErrors();
            using var quote = await client.CreateQuoteAsync(
                setup.Owner,
                QuoteRequests.RequiredBody(setup.Customer, "Tutar", amount)
            );
            var quoteErrors = (
                await quote.ShouldBeProblemAsync(HttpStatusCode.BadRequest, Validation)
            ).FieldErrors();
            directErrors.ShouldNotBeEmpty();
            directErrors.ShouldBe(quoteErrors.Where(e => e.Field == "amount").ToArray());
        }

        (await factory.TenantStateAsync(setup.Tenant)).ShouldBe(before);

        // Sınırlar kabul: 200 karakter konu, ₺0,01 tutar.
        var created = await client.CreateDirectJobOkAsync(
            setup.Owner,
            JobRequests.DirectJobBody(setup.Customer, new string('k', 200), today, "0,01")
        );
        var job = await factory.StoredJobAsync(setup.Tenant, created.JobId());
        job.Subject!.Length.ShouldBe(200);
        job.ContractAmount.ShouldBe(0.01m);
    }

    [Fact]
    public async Task PreviewDirectJob_Invalid_NothingWritten()
    {
        using var client = factory.CreateClient();
        var setup = await SetupAsync(client, "Önizleme");
        var today = factory.Today();
        var before = await factory.TenantStateAsync(setup.Tenant);

        var invalid = new (Dictionary<string, object?> Body, (string, string) Error)[]
        {
            (
                JobRequests.DirectJobBody(setup.Customer, "x", today.AddDays(1), "1.000,00"),
                ("date", "Sözleşme tarihi bugünden ileri olamaz.")
            ),
            (
                JobRequests.DirectJobBody(setup.Customer, "x", today, "0,00"),
                ("amount", "Tutar 0'dan büyük olmalı.")
            ),
            (
                JobRequests.DirectJobBody(setup.Customer, "x", today, "1.000,00", "yok"),
                ("template", "Dağıtım şablonunu seçin.")
            ),
            (
                JobRequests.DirectJobBody(setup.Customer, "x", today, "1.000,00", Equal, 13),
                ("installments", "Taksit sayısı 2 ile 12 arasında olmalı.")
            ),
        };
        foreach (var (body, error) in invalid)
        {
            using var response = await client.PreviewDirectJobAsync(
                setup.Owner,
                JobRequests.DirectPreviewBodyOf(body)
            );
            (await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, Validation))
                .FieldErrors()
                .ShouldBe([error]);
        }

        // Elle şablonda satır hataları 200 ile (kazanma önizlemesi gibi).
        var manual = await client.PreviewDirectJobOkAsync(
            setup.Owner,
            JobRequests.DirectPreviewBodyOf(
                JobRequests.DirectManualBody(
                    setup.Customer,
                    "x",
                    today,
                    "1.000,00",
                    (today.Month(), "400,00")
                )
            )
        );
        manual.Text("difference").ShouldBe("600.00");
        manual
            .GetProperty("errors")
            .GetProperty("lines")[0]
            .GetString()
            .ShouldBe("Satırların toplamı sözleşme tutarına eşit olmalı (kalan ₺600,00).");

        // Geçerli önizleme de yazmaz.
        await client.PreviewDirectJobOkAsync(
            setup.Finance,
            JobRequests.DirectPreviewBodyOf(
                JobRequests.DirectJobBody(setup.Customer, "x", today, "1.000,00", Equal, 2)
            )
        );

        (await factory.TenantStateAsync(setup.Tenant)).ShouldBe(before);
    }

    [Theory]
    [InlineData("append-throws")]
    [InlineData("insert-rejected")]
    public async Task CreateDirectJob_EventFails_NothingWritten(string failure)
    {
        using var client = factory.CreateClient();
        var setup = await SetupAsync(client, $"Atomik {failure}");
        var body = JobRequests.DirectJobBody(
            setup.Customer,
            "Atomik",
            factory.Today(),
            "3.000,00",
            Equal,
            3
        );
        var before = await factory.TenantStateAsync(setup.Tenant);

        await using var failing = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                var original = services.Last(d => d.ServiceType == typeof(IEventLog));
                services.Remove(original);
                services.AddScoped<IEventLog>(provider => new FailingEventLog(
                    (IEventLog)
                        ActivatorUtilities.CreateInstance(provider, original.ImplementationType!),
                    failure
                ));
            })
        );
        using var failingClient = failing.CreateClient();
        using (var response = await failingClient.CreateDirectJobAsync(setup.Owner, body))
        {
            await response.ShouldBeProblemAsync(HttpStatusCode.InternalServerError, "server.error");
        }

        // İş, satır, olay ve sayaç değişmez.
        (await factory.TenantStateAsync(setup.Tenant)).ShouldBe(before);

        // Yazılabildiğinde numara atlanmaz.
        var created = await client.CreateDirectJobOkAsync(setup.Owner, body);
        created.Text("number").ShouldBe("İŞ-001");
        (await factory.TenantStateAsync(setup.Tenant)).ShouldBe(
            (before.Jobs + 1, before.Lines + 3, before.Events + 1, (int?)1)
        );
    }

    [Fact]
    public async Task CreateDirectJob_Concurrent_DistinctNumbers()
    {
        using var client = factory.CreateClient();
        var setup = await SetupAsync(client, "Eşzamanlı");
        var today = factory.Today();

        // Kurumun ilk işleri: sayaç satırı da aynı anda açılmaya çalışılır.
        var responses = await Task.WhenAll(
            Enumerable
                .Range(1, 8)
                .Select(i =>
                    client.CreateDirectJobAsync(
                        setup.Owner,
                        JobRequests.DirectJobBody(setup.Customer, $"Paralel {i}", today, "100,00")
                    )
                )
        );

        var numbers = new List<string>();
        foreach (var response in responses)
        {
            using (response)
            {
                response.StatusCode.ShouldBe(
                    HttpStatusCode.Created,
                    await response.Content.ReadAsStringAsync()
                );
                numbers.Add((await response.ReadElementAsync()).Text("number"));
            }
        }

        numbers
            .Order(StringComparer.Ordinal)
            .ShouldBe(Enumerable.Range(1, 8).Select(n => $"İŞ-{n:000}"));
        var state = await factory.TenantStateAsync(setup.Tenant);
        (state.Jobs, state.Lines, state.Counter).ShouldBe((8, 8, (int?)8));
    }

    [Fact]
    public async Task WinAndDirect_ShareCounter()
    {
        using var client = factory.CreateClient();
        var setup = await SetupAsync(client, "Ortak Sayaç");
        var today = factory.Today();

        var first = await client.SentAsync(setup.Owner, setup.Customer, "Kazan 1", today, today);
        await client.WinOkAsync(setup.Owner, first, today);
        (await client.JobOkAsync(setup.Owner, first.Id())).Text("number").ShouldBe("İŞ-001");

        var direct = await client.CreateDirectJobOkAsync(
            setup.Owner,
            JobRequests.DirectJobBody(setup.Customer, "Doğrudan 1", today, "100,00")
        );
        direct.Text("number").ShouldBe("İŞ-002");

        // Kazanma ve teklifsiz açılış aynı anda: iki farklı ardışık numara.
        var second = await client.SentAsync(setup.Owner, setup.Customer, "Kazan 2", today, today);
        var win = client.WinQuoteAsync(
            setup.Owner,
            second.Id(),
            QuoteWinRequests.WinBody(today, second.Version())
        );
        var open = client.CreateDirectJobAsync(
            setup.Owner,
            JobRequests.DirectJobBody(setup.Customer, "Doğrudan 2", today, "100,00")
        );
        await Task.WhenAll(win, open);
        using (var winResponse = await win)
        {
            winResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        string directNumber;
        using (var openResponse = await open)
        {
            openResponse.StatusCode.ShouldBe(HttpStatusCode.Created);
            directNumber = (await openResponse.ReadElementAsync()).Text("number");
        }

        var winNumber = (await client.JobOkAsync(setup.Owner, second.Id())).Text("number");
        new[] { winNumber, directNumber }
            .Order(StringComparer.Ordinal)
            .ShouldBe(["İŞ-003", "İŞ-004"]);
        (await factory.TenantStateAsync(setup.Tenant)).Counter.ShouldBe((int?)4);
    }

    [Fact]
    public async Task CreateDirectJob_EventRow()
    {
        using var client = factory.CreateClient();
        var setup = await SetupAsync(client, "Olay");
        var marker = $"Gizli-konu-{CustomerRequests.NewToken()}";

        var created = await client.CreateDirectJobOkAsync(
            setup.Finance,
            JobRequests.DirectJobBody(
                setup.Customer,
                marker,
                factory.Today(),
                "45.678,00",
                Recurring,
                12
            )
        );

        var entry = (await factory.JobEventsAsync(setup.Tenant, created.JobId())).Single();
        entry.Type.ShouldBe(EventLogType.JobOpened);
        entry.EntityType.ShouldBe(EventLogEntry.JobEntityType);
        entry.EntityId.ShouldBe(created.JobId());
        entry.RelatedEntityId.ShouldBeNull();
        entry.JobNumber.ShouldBe(created.Text("number"));
        entry.AllocationTemplate.ShouldBe(AllocationTemplate.Recurring);
        entry.Installments.ShouldBe(12);
        entry.UserId.ShouldBe(setup.FinanceUser.UserId);
        entry.Amount.ShouldBeNull();
        entry.PastMonthCorrection.ShouldBeNull();

        // Satırın hiçbir sütunu konu, müşteri ya da tutar taşımaz.
        List<string> rows = [];
        await factory.WithTenantDbAsync(setup.Tenant, async db =>
            rows = await db
                .Database.SqlQuery<string>(
                    $"SELECT to_jsonb(e)::text AS \"Value\" FROM event_log e WHERE e.entity_id = {created.JobId()}"
                )
                .ToListAsync()
        );
        var row = rows.Single();
        row.ShouldContain("\"JobOpened\"");
        row.ShouldNotContain(marker);
        row.ShouldNotContain(setup.Customer.ToString());
        row.ShouldNotContain("45678");
        row.ShouldNotContain("548136");
    }

    [Fact]
    public async Task DirectJobEvent_UpdateDelete_Rejected()
    {
        using var client = factory.CreateClient();
        var setup = await SetupAsync(client, "Salt Ekleme");
        var created = await client.CreateDirectJobOkAsync(
            setup.Owner,
            JobRequests.DirectJobBody(setup.Customer, "Salt", factory.Today(), "100,00")
        );
        var jobId = created.JobId();
        var before = await factory.JobEventsAsync(setup.Tenant, jobId);

        // Kayıt anında koruyucu.
        foreach (var change in new[] { "job-number", "installments", "remove" })
        {
            await factory.WithTenantDbAsync(setup.Tenant, async db =>
            {
                var entry = await db.EventLog.SingleAsync(e => e.EntityId == jobId);
                switch (change)
                {
                    case "job-number":
                        db.Entry(entry).Property(e => e.JobNumber).CurrentValue = "İŞ-999";
                        break;
                    case "installments":
                        db.Entry(entry).Property(e => e.Installments).CurrentValue = 12;
                        break;
                    default:
                        db.EventLog.Remove(entry);
                        break;
                }

                var error = await Should.ThrowAsync<InvalidOperationException>(() =>
                    db.SaveChangesAsync()
                );
                error.Message.ShouldBe(AppendOnlyGuard.Message);
            });
        }

        // Veritabanı tetikleyicisi.
        await factory.WithTenantDbAsync(setup.Tenant, async db =>
        {
            var rows = db.EventLog.Where(e => e.EntityId == jobId);
            var update = await Should.ThrowAsync<PostgresException>(() =>
                rows.ExecuteUpdateAsync(s => s.SetProperty(e => e.JobNumber, "İŞ-777"))
            );
            update.SqlState.ShouldBe("P0001");
            var delete = await Should.ThrowAsync<PostgresException>(() =>
                rows.ExecuteDeleteAsync()
            );
            delete.SqlState.ShouldBe("P0001");
        });

        (await factory.JobEventsAsync(setup.Tenant, jobId))
            .Select(e => (e.Id, e.Type, e.JobNumber, e.Installments))
            .ShouldBe(before.Select(e => (e.Id, e.Type, e.JobNumber, e.Installments)));
    }

    [Fact]
    public async Task CreateDirectJob_PastMonth_NoFlag()
    {
        await using var app = factory.AtInstant(December17);
        using var client = app.CreateClient();
        var setup = await SetupAsync(client, "Geçmiş Ay");
        var before = await client.ScorecardOkAsync(setup.Owner);
        before.FlaggedPeriods().ShouldBeEmpty();

        var created = await client.CreateDirectJobOkAsync(
            setup.Finance,
            JobRequests.DirectJobBody(
                setup.Customer,
                "Geçmiş",
                new DateOnly(2026, 10, 5),
                "3.000,00",
                Equal,
                3,
                "2026-10"
            )
        );

        (await client.ScorecardOkAsync(setup.Owner)).FlaggedPeriods().ShouldBeEmpty();
        (await factory.JobEventsAsync(setup.Tenant, created.JobId()))
            .Single()
            .PastMonthCorrection.ShouldBeNull();
    }

    [Fact]
    public async Task RevenueLineDetail_DirectJob()
    {
        await using var app = factory.AtInstant(December17);
        using var client = app.CreateClient();
        var setup = await SetupAsync(client, "Satır Paneli");
        var created = await client.CreateDirectJobOkAsync(
            setup.Finance,
            JobRequests.DirectJobBody(
                setup.Customer,
                "Kompresör bakım sözleşmesi 2027",
                ContractDate,
                "360.000,00",
                Equal,
                4,
                "2027-01"
            )
        );

        var line = await client.LineOkAsync(
            setup.Owner,
            created.GetProperty("firstLineId").GetGuid()
        );
        line.Has("quoteId").ShouldBeFalse();
        line.Has("quoteNumber").ShouldBeFalse();
        line.Text("subject").ShouldBe("Kompresör bakım sözleşmesi 2027");
        line.Text("wonDate").ShouldBe("2026-12-15");
        line.Text("jobNumber").ShouldBe(created.Text("number"));
        line.Text("customerTitle").ShouldBe(setup.CustomerTitle);
        line.Text("period").ShouldBe("2027-01");
        line.Text("amount").ShouldBe("90000.00");
        line.Text("status").ShouldBe("pending");
        var opened = line.GetProperty("events").EnumerateArray().Single();
        opened.Text("type").ShouldBe("job_opened");
        opened.Text("userName").ShouldBe(setup.FinanceUser.UserName);
        opened.Text("jobNumber").ShouldBe(created.Text("number"));
        opened.GetProperty("occurredAt").GetDateTimeOffset().ShouldBe(December17);

        // Tekliften açılan işin satır paneli değişmez: teklif alanları var, konu ve açılış olayı yok.
        var (quote, job) = await client.WonJobAsync(
            setup.Owner,
            setup.Customer,
            "Kazanılan",
            Today17,
            "2.000,00",
            2
        );
        var won = await client.LineOkAsync(setup.Owner, job.JobLines()[0].Id());
        won.GetProperty("quoteId").GetGuid().ShouldBe(quote.Id());
        won.Text("quoteNumber").ShouldBe(quote.Number());
        won.Has("subject").ShouldBeFalse();
        won.GetProperty("events").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task RevenueLines_Search_FindsDirectJob()
    {
        using var client = factory.CreateClient();
        var setup = await SetupAsync(client, "Arama");
        var created = await client.CreateDirectJobOkAsync(
            setup.Owner,
            JobRequests.DirectJobBody(setup.Customer, "Aranan", factory.Today(), "100,00")
        );
        var lineId = created.GetProperty("firstLineId").GetGuid();

        foreach (var search in new[] { "iş-001", "İŞ-001", setup.CustomerTitle })
        {
            var page = await client.ListLinesOkAsync(setup.Owner, "all", search);
            page.Items().Select(i => i.Id()).ShouldBe([lineId]);
            page.Items()[0].Text("jobNumber").ShouldBe("İŞ-001");
            page.Items()[0].Text("customerTitle").ShouldBe(setup.CustomerTitle);
        }

        (await client.ListLinesOkAsync(setup.Owner))
            .Items()
            .Select(i => i.Id())
            .ShouldContain(lineId);
    }

    [Fact]
    public async Task DirectJob_CollectSplitOverdue()
    {
        await using var app = factory.AtInstant(December17);
        using var client = app.CreateClient();
        var setup = await SetupAsync(client, "Tahsilat");
        var created = await client.CreateDirectJobOkAsync(
            setup.Owner,
            JobRequests.DirectJobBody(
                setup.Customer,
                "Tahsilat",
                new DateOnly(2026, 11, 3),
                "200.000,00",
                Equal,
                2,
                "2026-11"
            )
        );
        var jobId = created.JobId();
        var firstId = created.GetProperty("firstLineId").GetGuid();

        // Dönemi geçmiş BEKLİYOR satır GECİKTİ hesaplanır.
        var overdue = await client.LineOkAsync(setup.Owner, firstId);
        overdue.Text("status").ShouldBe("overdue");
        overdue.GetProperty("overdueDays").GetInt32().ShouldBe(17);

        // Kısmi tahsilat satırı böler; toplam sözleşmeye eşit kalır.
        var collected = await client.CollectOkAsync(setup.Finance, firstId, "30.000,00", Today17);
        collected.Text("status").ShouldBe("collected");
        collected.Text("amount").ShouldBe("30000.00");
        var lines = await factory.LinesOfJobAsync(setup.Tenant, jobId);
        lines
            .Select(l => (l.Period.ToString(), l.Amount, l.Status))
            .ShouldBe(
                [
                    ("2026-11", 30_000m, RevenueLineStatus.Collected),
                    ("2026-11", 70_000m, RevenueLineStatus.Pending),
                    ("2026-12", 100_000m, RevenueLineStatus.Pending),
                ],
                ignoreOrder: true
            );
        await factory.ShouldKeepContractSumAsync(setup.Tenant, jobId);
        var remainder = lines.Single(l => l.Amount == 70_000m);
        (await client.LineOkAsync(setup.Owner, remainder.Id)).Text("status").ShouldBe("overdue");
        (await client.LineOkAsync(setup.Owner, lines.Single(l => l.Amount == 100_000m).Id))
            .Text("status")
            .ShouldBe("pending");
    }

    [Fact]
    public async Task DirectJob_CollectDateFloor()
    {
        await using var app = factory.AtInstant(December17);
        using var client = app.CreateClient();
        var setup = await SetupAsync(client, "Tahsilat Alt Sınır");
        var contract = new DateOnly(2026, 11, 3);
        var created = await client.CreateDirectJobOkAsync(
            setup.Owner,
            JobRequests.DirectJobBody(
                setup.Customer,
                "Alt sınır",
                contract,
                "2.000,00",
                Equal,
                2,
                "2026-11"
            )
        );
        var lines = await factory.LinesOfJobAsync(setup.Tenant, created.JobId());

        // Sözleşme tarihinden bir gün önce red (önizleme ve tahsilat).
        using (
            var preview = await client.PreviewCollectAsync(
                setup.Finance,
                lines[0].Id,
                "1.000,00",
                contract.AddDays(-1)
            )
        )
        {
            (await preview.ShouldBeProblemAsync(HttpStatusCode.BadRequest, Validation))
                .FieldErrors()
                .ShouldBe([
                    ("date", "Tahsilat tarihi işin sözleşme tarihinden (03.11.2026) önce olamaz."),
                ]);
        }

        var before = await factory.CollectionStateAsync(setup.Tenant);
        using (
            var collect = await client.CollectAsync(
                setup.Finance,
                lines[0].Id,
                CollectionRequests.CollectBody("1.000,00", contract.AddDays(-1), lines[0].Version)
            )
        )
        {
            (await collect.ShouldBeProblemAsync(HttpStatusCode.BadRequest, Validation))
                .FieldErrors()
                .ShouldBe([
                    ("date", "Tahsilat tarihi işin sözleşme tarihinden (03.11.2026) önce olamaz."),
                ]);
        }

        (await factory.CollectionStateAsync(setup.Tenant)).ShouldBe(before);

        // Sözleşme tarihi ve bugün kabul.
        (await client.CollectOkAsync(setup.Finance, lines[0].Id, "1.000,00", contract))
            .Text("status")
            .ShouldBe("collected");
        (await client.CollectOkAsync(setup.Finance, lines[1].Id, "1.000,00", Today17))
            .Text("status")
            .ShouldBe("collected");

        // Tekliften açılan işin mesajı değişmez.
        var (_, job) = await client.WonJobAsync(
            setup.Owner,
            setup.Customer,
            "Kazanılan",
            Today17,
            "1.000,00",
            1
        );
        using var won = await client.PreviewCollectAsync(
            setup.Finance,
            job.JobLines()[0].Id(),
            "1.000,00",
            Today17.AddDays(-1)
        );
        (await won.ShouldBeProblemAsync(HttpStatusCode.BadRequest, Validation))
            .FieldErrors()
            .ShouldBe([
                ("date", "Tahsilat tarihi işin kazanma tarihinden (17.12.2026) önce olamaz."),
            ]);
    }

    [Fact]
    public async Task DirectJob_WinRateAndPipelineUnchanged()
    {
        using var client = factory.CreateClient();
        var setup = await SetupAsync(client, "Teklif Hattı");
        var today = factory.Today();
        await client.SentAsync(setup.Owner, setup.Customer, "Açık", today, today, "5.000,00");
        var won = await client.SentAsync(setup.Owner, setup.Customer, "Kazanılan", today, today);
        await client.WinOkAsync(setup.Owner, won, today);
        var lost = await client.SentAsync(setup.Owner, setup.Customer, "Kaybedilen", today, today);
        await client.TransitionOkAsync(setup.Owner, lost, "lost", today, "price");

        var summary = (await client.SummaryOkAsync(setup.Owner)).GetRawText();
        var pipeline = (await client.ScorecardOkAsync(setup.Owner)).PipelineCard().GetRawText();
        var quotes = await factory.QuoteStateAsync(setup.Tenant);

        await client.CreateDirectJobOkAsync(
            setup.Owner,
            JobRequests.DirectJobBody(setup.Customer, "Doğrudan", today, "50.000,00", Equal, 2)
        );

        // Kazanma oranının girdileri (sonuçlanan teklifler) ve açık hat aynı; hiçbir teklif oluşmaz ya da değişmez.
        (await client.SummaryOkAsync(setup.Owner)).GetRawText().ShouldBe(summary);
        (await client.ScorecardOkAsync(setup.Owner)).PipelineCard().GetRawText().ShouldBe(pipeline);
        (await factory.QuoteStateAsync(setup.Tenant)).ShouldBe(quotes);
    }

    [Fact]
    public async Task DirectJob_ScorecardIncludesLines()
    {
        await using var app = factory.AtInstant(December17);
        using var client = app.CreateClient();
        var setup = await SetupAsync(client, "Karne");
        var before = await client.ScorecardOkAsync(setup.Owner);
        before.TargetCard().Text("actualWhole").ShouldBe("0");
        before.OverdueCard().Text("overdueWhole").ShouldBe("0");

        var created = await client.CreateDirectJobOkAsync(
            setup.Owner,
            JobRequests.DirectJobBody(
                setup.Customer,
                "Karne",
                new DateOnly(2026, 11, 2),
                "3.000,00",
                Equal,
                3,
                "2026-11"
            )
        );
        var lines = await factory.LinesOfJobAsync(setup.Tenant, created.JobId());
        await client.CollectOkAsync(setup.Finance, lines[1].Id, "1.000,00", Today17);

        var after = await client.ScorecardOkAsync(setup.Owner);
        after.TargetCard().Text("actualWhole").ShouldBe("1000");
        after.ChartMonth("2026-12").Text("actualWhole").ShouldBe("1000");
        after.OverdueCard().Text("overdueWhole").ShouldBe("1000");
        after.OverdueCard().GetProperty("overdueCount").GetInt32().ShouldBe(1);
        after.ProjectionMonth("2027-01").Text("plannedWhole").ShouldBe("1000");
    }

    [Fact]
    public async Task DirectJob_Cancel_ServerAccepts()
    {
        using var client = factory.CreateClient();
        var setup = await SetupAsync(client, "Sunucu İptal");
        var created = await client.CreateDirectJobOkAsync(
            setup.Owner,
            JobRequests.DirectJobBody(
                setup.Customer,
                "İptal",
                factory.Today(),
                "2.000,00",
                Equal,
                2
            )
        );
        var jobId = created.JobId();
        var stored = await factory.StoredJobAsync(setup.Tenant, jobId);

        // Plan R3: geçiş yanıtı iş kimliğiyle okunur; teklifsiz işte sunucu geçişi çalışır.
        using var response = await client.CancelJobAsync(
            setup.Finance,
            jobId,
            JobRequests.CancelBody("Sözleşme feshedildi", stored.Version)
        );
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var job = await response.ReadElementAsync();
        job.JobId().ShouldBe(jobId);
        job.Text("number").ShouldBe(created.Text("number"));
        job.Text("status").ShouldBe("cancelled");
        job.JobLines().ShouldAllBe(l => l.Text("status") == "cancelled");

        var events = await factory.JobEventsAsync(setup.Tenant, jobId);
        events.Select(e => e.Type).ShouldBe([EventLogType.JobOpened, EventLogType.JobCancelled]);
        events[1].RelatedEntityId.ShouldBeNull();
        var line = await client.LineOkAsync(
            setup.Owner,
            created.GetProperty("firstLineId").GetGuid()
        );
        line.Text("jobStatus").ShouldBe("cancelled");
        line.GetProperty("events")
            .EnumerateArray()
            .Select(e => e.Text("type"))
            .ShouldBe(["job_opened", "job_cancelled"]);
    }

    private async Task<Setup> SetupAsync(HttpClient client, string name)
    {
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Doğrudan {name} {token}", UserRole.Owner);
        var finance = await factory.AddUserAsync(
            tenant,
            $"Finans {name} {token}",
            UserRole.Finance
        );
        var owner = await client.TokenForAsync(factory, tenant);
        var title = $"Kartal Makine {name} {token}";
        var customer = await client.CreateCustomerIdAsync(owner, title);
        return new Setup(
            tenant,
            owner,
            finance,
            await client.TokenForAsync(factory, finance),
            customer,
            title
        );
    }

    /// <summary>Açılış 400 ve beklenen alan hatalarıyla reddedilir; hiçbir şey yazılmaz.</summary>
    private async Task RejectedAsync(
        HttpClient client,
        Setup setup,
        Dictionary<string, object?> body,
        params (string Field, string Message)[] errors
    )
    {
        var before = await factory.TenantStateAsync(setup.Tenant);
        using (
            var preview = await client.PreviewDirectJobAsync(
                setup.Owner,
                JobRequests.DirectPreviewBodyOf(body)
            )
        )
        {
            if (!JobCodesIsManual(body))
            {
                (await preview.ShouldBeProblemAsync(HttpStatusCode.BadRequest, Validation))
                    .FieldErrors()
                    .ShouldBe(errors, ignoreOrder: true);
            }
        }

        using var response = await client.CreateDirectJobAsync(setup.Owner, body);
        (await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, Validation))
            .FieldErrors()
            .ShouldBe(errors, ignoreOrder: true);
        (await factory.TenantStateAsync(setup.Tenant)).ShouldBe(before);
    }

    private static bool JobCodesIsManual(Dictionary<string, object?> body) =>
        body.TryGetValue("template", out var template)
        && template as string == QuoteWinRequests.Manual;

    /// <summary>Kurulduktan sonraki ilk müşteri okumasında saati kurumun gece yarısının ötesine alır (I-5).</summary>
    private sealed class MidnightGate(FakeTimeProvider clock)
    {
        public bool Armed { get; set; }

        public bool Crossed { get; private set; }

        public void Cross()
        {
            if (!Armed || Crossed)
            {
                return;
            }

            // 21:00:00.001 UTC = 18.12.2026 00:00:00.001 (Europe/Istanbul).
            clock.SetUtcNow(new DateTimeOffset(2026, 12, 17, 21, 0, 0, 1, TimeSpan.Zero));
            Crossed = true;
        }
    }

    /// <summary>Müşteri okumasından hemen önce <see cref="MidnightGate"/>'i tetikleyen sarmalayıcı (yalnız aktarım).</summary>
    private sealed class MidnightCustomerRepository(ICustomerRepository inner, MidnightGate gate)
        : ICustomerRepository
    {
        public Task<Customer?> GetAsync(Guid id, CancellationToken cancellationToken)
        {
            gate.Cross();
            return inner.GetAsync(id, cancellationToken);
        }

        public Task<Customer?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken) =>
            inner.GetForUpdateAsync(id, cancellationToken);

        public Task<CustomerTitleMatch?> FindByTitleKeyAsync(
            string titleKey,
            CancellationToken cancellationToken
        ) => inner.FindByTitleKeyAsync(titleKey, cancellationToken);

        public Task<CustomerPageResult> ListAsync(
            string? foldedSearch,
            int page,
            CancellationToken cancellationToken
        ) => inner.ListAsync(foldedSearch, page, cancellationToken);

        public Task AddAsync(Customer customer, CancellationToken cancellationToken) =>
            inner.AddAsync(customer, cancellationToken);

        public Task<IReadOnlySet<string>> ListTitleKeysAsync(CancellationToken cancellationToken) =>
            inner.ListTitleKeysAsync(cancellationToken);

        public Task<IReadOnlyDictionary<string, CustomerTitleMatch>> ListTitleIndexAsync(
            CancellationToken cancellationToken
        ) => inner.ListTitleIndexAsync(cancellationToken);

        public Task AddRangeAsync(
            IReadOnlyList<Customer> customers,
            CancellationToken cancellationToken
        ) => inner.AddRangeAsync(customers, cancellationToken);

        public Task UpdateAsync(
            Customer customer,
            uint expectedVersion,
            CancellationToken cancellationToken
        ) => inner.UpdateAsync(customer, expectedVersion, cancellationToken);
    }

    private sealed record Setup(
        TestTenant Tenant,
        string Owner,
        TestTenant FinanceUser,
        string Finance,
        Guid Customer,
        string CustomerTitle
    );

    /// <summary>İş olayı eklenirken düşen ya da veritabanının reddettiği olay kaydı (0031 deseni).</summary>
    private sealed class FailingEventLog(IEventLog inner, string failure) : IEventLog
    {
        public void Append(EventLogEntry entry)
        {
            if (entry.EntityType == EventLogEntry.JobEntityType)
            {
                switch (failure)
                {
                    case "append-throws":
                        throw new InvalidOperationException("Test: olay kaydı yazılamadı.");
                    case "insert-rejected":
                        typeof(EventLogEntry)
                            .GetProperty(
                                nameof(EventLogEntry.UserId),
                                BindingFlags.Public | BindingFlags.Instance
                            )!
                            .SetValue(entry, Guid.CreateVersion7());
                        break;
                }
            }

            inner.Append(entry);
        }

        public Task<IReadOnlyList<EventLogView>> ListForQuoteAsync(
            Guid quoteId,
            CancellationToken cancellationToken
        ) => inner.ListForQuoteAsync(quoteId, cancellationToken);
    }
}
