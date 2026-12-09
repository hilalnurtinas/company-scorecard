using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0011 — AC-1 (GÖNDERİLDİ'den kazanma, AKTİF iş), AC-2 (REVİZYONDA'dan: geçerli tutar, taslak
/// gönderilmedi), AC-3 (geçersiz durumlardan ve geçiş ucundan kazanma reddi; hiçbir şey yazılmaz), AC-4
/// (tarih kuralı), AC-5/6/7 (dağıtım uçtan uca: tek seferlik, alan hataları, önizleme) ve AC-11 (iş
/// bölümü, liste rozeti ve süzgeç, açık hat kartları).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed partial class QuoteWinTests(ApiFactory factory)
{
    [Fact]
    public async Task WinQuote_Sent_WonWithActiveJob()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var today = factory.Today();

        foreach (var winner in new[] { factory.TenantA, factory.TenantASales })
        {
            var session = await client.TokenForAsync(factory, winner);
            var customerId = await client.CreateCustomerIdAsync(
                owner,
                $"Kazanma {winner.Role} {token}"
            );
            var sent = await client.SentAsync(
                owner,
                customerId,
                $"Kazanma {winner.Role} {token}",
                today.AddDays(-5),
                today.AddDays(-3),
                "1.250.000,50"
            );

            var won = await client.WinOkAsync(
                session,
                sent,
                today.AddDays(-1),
                QuoteWinRequests.Equal,
                3
            );

            won.Text("status").ShouldBe("won");
            won.Text("closedDate").ShouldBe(today.AddDays(-1).Iso());
            won.Text("amount").ShouldBe("1250000.50");
            won.Has("ageDays").ShouldBeFalse();
            won.Version().ShouldNotBe(sent.Version());
            var jobNumber = won.Text("jobNumber");
            JobNumberPattern().IsMatch(jobNumber).ShouldBeTrue(jobNumber);
            (await client.GetQuoteOkAsync(owner, sent.Id()))
                .GetRawText()
                .ShouldBe(won.GetRawText());

            var job = (await factory.JobsForQuoteAsync(factory.TenantA, sent.Id())).Single();
            job.Number.ShouldBe(jobNumber);
            job.OrganizationId.ShouldBe(factory.TenantA.OrganizationId);
            job.Status.ShouldBe(JobStatus.Active);
            job.ContractAmount.ShouldBe(1_250_000.50m);
            job.WonDate.ShouldBe(today.AddDays(-1));
            job.CustomerId.ShouldBe(customerId);
            job.Template.ShouldBe(AllocationTemplate.EqualInstallments);
            job.Installments.ShouldBe(3);
            job.Lines.OrderBy(l => l.Period)
                .Select(l => (l.Period.ToString(), l.Amount, l.Status))
                .ShouldBe([
                    (today.AddDays(-1).Month(), 416_666.83m, RevenueLineStatus.Pending),
                    (today.AddDays(-1).Month(1), 416_666.83m, RevenueLineStatus.Pending),
                    (today.AddDays(-1).Month(2), 416_666.84m, RevenueLineStatus.Pending),
                ]);
            job.Lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);
        }
    }

    [Fact]
    public async Task WinQuote_Revised_CurrentAmountDraftUnsent()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Revizyon Kazan {token}");
        var today = factory.Today();
        var revised = await client.RevisedAsync(
            owner,
            customerId,
            $"Revizyon Kazan {token}",
            today.AddDays(-4),
            today,
            "100.000"
        );
        revised = await client.UpdateRevisionOkAsync(
            owner,
            revised,
            $"Revizyon Kazan {token}",
            "120.000"
        );
        revised.Text("status").ShouldBe("revised");
        revised.Draft().Text("amount").ShouldBe("120000.00");
        var rowsBefore = await factory.RevisionRowsAsync(factory.TenantA, revised.Id());

        // Önizlemede sözleşme tutarı geçerli (R0) tutardır.
        var preview = await client.PreviewOkAsync(
            owner,
            revised.Id(),
            today,
            QuoteWinRequests.OneTime,
            null,
            today.Month()
        );
        preview.Text("contractAmount").ShouldBe("100000.00");

        var won = await client.WinOkAsync(owner, revised, today);

        won.Text("status").ShouldBe("won");
        won.Text("amount").ShouldBe("100000.00");
        won.Text("currentRevision").ShouldBe("R0");
        won.Has("draftRevision").ShouldBeFalse();
        var job = (await factory.JobsForQuoteAsync(factory.TenantA, revised.Id())).Single();
        job.ContractAmount.ShouldBe(100_000m);
        job.Lines.Single().Amount.ShouldBe(100_000m);

        // Taslak sürüm değişmedi ve "gönderilmedi" olarak kaldı.
        (await factory.RevisionRowsAsync(factory.TenantA, revised.Id()))
            .Snapshot()
            .ShouldBe(rowsBefore.Snapshot());
        var revisions = await client.RevisionsOkAsync(owner, revised.Id());
        revisions
            .Select(r => (r.Text("revision"), r.Text("state"), r.Text("amount")))
            .ShouldBe([("R0", "sent", "100000.00"), ("R1", "unsent", "120000.00")]);
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("lost")]
    [InlineData("abandoned")]
    [InlineData("won")]
    public async Task WinQuote_InvalidStatus_RejectedNothingWritten(string status)
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Geçersiz Kazan {token}", UserRole.Owner);
        var owner = await client.TokenForAsync(factory, tenant);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Geçersiz Kazan {token}");
        var today = factory.Today();
        var quote = status switch
        {
            "draft" => await client.DraftAsync(owner, customerId, $"GK {token}", today),
            "lost" => await client.TransitionOkAsync(
                owner,
                await client.SentAsync(owner, customerId, $"GK {token}", today, today),
                "lost",
                today,
                "price"
            ),
            "abandoned" => await client.TransitionOkAsync(
                owner,
                await client.DraftAsync(owner, customerId, $"GK {token}", today),
                "abandoned",
                today
            ),
            "won" => await client.WinOkAsync(
                owner,
                await client.SentAsync(owner, customerId, $"GK {token}", today, today),
                today
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(status)),
        };
        var before = await factory.TenantStateAsync(tenant);
        var jobsBefore = await factory.JobsForQuoteAsync(tenant, quote.Id());

        using var response = await client.WinQuoteAsync(
            owner,
            quote.Id(),
            QuoteWinRequests.WinBody(today, quote.Version(), QuoteWinRequests.Equal, 3)
        );
        await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, "quote.invalid_transition");
        using var preview = await client.PreviewWinAsync(
            owner,
            quote.Id(),
            today,
            QuoteWinRequests.OneTime,
            null,
            today.Month()
        );
        await preview.ShouldBeProblemAsync(HttpStatusCode.Conflict, "quote.invalid_transition");

        (await client.GetQuoteOkAsync(owner, quote.Id())).GetRawText().ShouldBe(quote.GetRawText());
        (await factory.TenantStateAsync(tenant)).ShouldBe(before);
        (await factory.JobsForQuoteAsync(tenant, quote.Id())).Count.ShouldBe(jobsBefore.Count);
        (await factory.JobsForQuoteAsync(tenant, quote.Id())).Count.ShouldBe(
            status == "won" ? 1 : 0
        );
    }

    [Fact]
    public async Task TransitionQuote_TargetWon_Rejected()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Geçiş Won {token}", UserRole.Owner);
        var owner = await client.TokenForAsync(factory, tenant);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Geçiş Won {token}");
        var today = factory.Today();
        var sent = await client.SentAsync(owner, customerId, $"GW {token}", today, today);
        var revised = await client.RevisedAsync(owner, customerId, $"GW R {token}", today, today);
        var won = await client.WinOkAsync(
            owner,
            await client.SentAsync(owner, customerId, $"GW K {token}", today, today),
            today
        );

        foreach (var quote in new[] { sent, revised, won })
        {
            var before = await factory.TenantStateAsync(tenant);
            using var response = await client.TransitionQuoteAsync(
                owner,
                quote.Id(),
                QuoteTransitionRequests.TransitionBody("won", today, quote.Version())
            );
            var problem = await response.ShouldBeProblemAsync(
                HttpStatusCode.Conflict,
                "quote.invalid_transition"
            );
            problem.Text("title").ShouldBe("Bu teklifin durumu bu şekilde değiştirilemez.");
            (await client.GetQuoteOkAsync(owner, quote.Id()))
                .GetRawText()
                .ShouldBe(quote.GetRawText());
            (await factory.TenantStateAsync(tenant)).ShouldBe(before);
        }

        // KAZANILDI'dan hiçbir geçiş yok.
        foreach (var target in new[] { "sent", "revised", "lost", "abandoned" })
        {
            using var response = await client.TransitionQuoteAsync(
                owner,
                won.Id(),
                QuoteTransitionRequests.TransitionBody(target, today, won.Version(), "price")
            );
            await response.ShouldBeProblemAsync(
                HttpStatusCode.Conflict,
                "quote.invalid_transition"
            );
        }

        (await factory.JobsForQuoteAsync(tenant, sent.Id())).ShouldBeEmpty();
        (await factory.JobsForQuoteAsync(tenant, revised.Id())).ShouldBeEmpty();
    }

    [Fact]
    public async Task WinQuote_DateRules_RejectedAndAccepted()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Kazanma Tarihi {token}", UserRole.Sales);
        var session = await client.TokenForAsync(factory, tenant);
        var customerId = await client.CreateCustomerIdAsync(session, $"Kazanma Tarihi {token}");
        var today = factory.Today();
        var sentDate = today.AddDays(-3);
        var first = await client.SentAsync(session, customerId, $"KT1 {token}", sentDate, sentDate);
        var second = await client.SentAsync(
            session,
            customerId,
            $"KT2 {token}",
            sentDate,
            sentDate
        );
        var before = await factory.TenantStateAsync(tenant);
        var sentText = sentDate.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

        foreach (
            var (date, message) in new[]
            {
                (today.AddDays(1), "Kazanma tarihi bugünden ileri olamaz."),
                (
                    sentDate.AddDays(-1),
                    $"Kazanma tarihi gönderim tarihinden ({sentText}) önce olamaz."
                ),
            }
        )
        {
            using var response = await client.WinQuoteAsync(
                session,
                first.Id(),
                QuoteWinRequests.WinBody(date, first.Version())
            );
            var problem = await response.ShouldBeProblemAsync(
                HttpStatusCode.BadRequest,
                "request.validation_failed"
            );
            problem.FieldErrors().ShouldBe(new[] { ("date", message) });

            using var preview = await client.PreviewWinAsync(
                session,
                first.Id(),
                date,
                QuoteWinRequests.OneTime,
                null,
                date.Month()
            );
            (
                await preview.ShouldBeProblemAsync(
                    HttpStatusCode.BadRequest,
                    "request.validation_failed"
                )
            )
                .FieldErrors()
                .ShouldBe(new[] { ("date", message) });
            await factory.ShouldBeUnchangedAsync(client, session, tenant, first, before);
        }

        (await client.WinOkAsync(session, first, today)).Text("closedDate").ShouldBe(today.Iso());
        (await client.WinOkAsync(session, second, sentDate))
            .Text("closedDate")
            .ShouldBe(sentDate.Iso());
        (await factory.JobsForQuoteAsync(tenant, second.Id())).Single().WonDate.ShouldBe(sentDate);
    }

    [Fact]
    public async Task WinQuote_OneTime_SingleLine()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Tek Seferlik {token}");
        var today = factory.Today();
        var sent = await client.SentAsync(
            owner,
            customerId,
            $"Tek {token}",
            today,
            today,
            "42.750,49"
        );

        var won = await client.WinOkAsync(
            owner,
            sent,
            today,
            QuoteWinRequests.OneTime,
            startPeriod: today.Month(2)
        );

        var job = await client.JobOkAsync(owner, sent.Id());
        job.Text("number").ShouldBe(won.Text("jobNumber"));
        job.Text("status").ShouldBe("active");
        job.Text("template").ShouldBe("one_time");
        job.GetProperty("installments").GetInt32().ShouldBe(1);
        job.Text("contractAmount").ShouldBe("42750.49");
        job.Text("startPeriod").ShouldBe(today.Month(2));
        var lines = job.GetProperty("lines").EnumerateArray().ToArray();
        lines.Length.ShouldBe(1);
        lines[0].Text("period").ShouldBe(today.Month(2));
        lines[0].Text("amount").ShouldBe("42750.49");
        lines[0].Text("status").ShouldBe("pending");
        (await factory.JobsForQuoteAsync(factory.TenantA, sent.Id()))
            .Single()
            .Lines.Single()
            .Amount.ShouldBe(42_750.49m);
    }

    [Fact]
    public async Task WinQuote_AllocationRules_FieldErrorsNothingWritten()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Dağıtım Kuralı {token}", UserRole.Owner);
        var owner = await client.TokenForAsync(factory, tenant);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Dağıtım Kuralı {token}");
        var today = factory.Today();
        var small = await client.SentAsync(owner, customerId, $"DK {token}", today, today, "0,05");
        var before = await factory.TenantStateAsync(tenant);

        foreach (
            var (template, installments, start, field, message) in new (
                string,
                int?,
                string,
                string,
                string
            )[]
            {
                (
                    QuoteWinRequests.Equal,
                    1,
                    today.Month(),
                    "installments",
                    "Taksit sayısı 2 ile 12 arasında olmalı."
                ),
                (
                    QuoteWinRequests.Equal,
                    13,
                    today.Month(),
                    "installments",
                    "Taksit sayısı 2 ile 12 arasında olmalı."
                ),
                (
                    QuoteWinRequests.Equal,
                    null,
                    today.Month(),
                    "installments",
                    "Taksit sayısı 2 ile 12 arasında olmalı."
                ),
                (
                    QuoteWinRequests.Equal,
                    6,
                    today.Month(),
                    "installments",
                    "Her taksit en az ₺0,01 olmalı."
                ),
                (
                    QuoteWinRequests.OneTime,
                    null,
                    today.Month(-1),
                    "startPeriod",
                    "Başlangıç dönemi kazanma ayından önce olamaz."
                ),
                (
                    QuoteWinRequests.OneTime,
                    null,
                    today.Month(13),
                    "startPeriod",
                    "Başlangıç dönemi en fazla 12 ay ileri olabilir."
                ),
                ("monthly", null, today.Month(), "template", "Dağıtım şablonunu seçin."),
                (
                    QuoteWinRequests.OneTime,
                    null,
                    "2026-13",
                    "startPeriod",
                    "Başlangıç dönemini seçin."
                ),
            }
        )
        {
            using var response = await client.WinQuoteAsync(
                owner,
                small.Id(),
                QuoteWinRequests.WinBody(today, small.Version(), template, installments, start)
            );
            var problem = await response.ShouldBeProblemAsync(
                HttpStatusCode.BadRequest,
                "request.validation_failed"
            );
            problem.FieldErrors().ShouldBe(new[] { (field, message) });

            using var preview = await client.PreviewWinAsync(
                owner,
                small.Id(),
                today,
                template,
                installments,
                start
            );
            (
                await preview.ShouldBeProblemAsync(
                    HttpStatusCode.BadRequest,
                    "request.validation_failed"
                )
            )
                .FieldErrors()
                .ShouldBe(new[] { (field, message) });
            await factory.ShouldBeUnchangedAsync(client, owner, tenant, small, before);
        }

        // ₺0,05 / 5 → beş kez 0,01 kabul.
        await client.WinOkAsync(owner, small, today, QuoteWinRequests.Equal, 5);
        (await client.JobOkAsync(owner, small.Id()))
            .GetProperty("lines")
            .EnumerateArray()
            .Select(l => l.Text("amount"))
            .ShouldBe(["0.01", "0.01", "0.01", "0.01", "0.01"]);
    }

    [Fact]
    public async Task WinPreview_EqualInstallments_LinesTotalNothingWritten()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Önizleme {token}", UserRole.Sales);
        var session = await client.TokenForAsync(factory, tenant);
        var customerId = await client.CreateCustomerIdAsync(session, $"Önizleme {token}");
        var today = factory.Today();
        var sent = await client.SentAsync(
            session,
            customerId,
            $"Önizleme {token}",
            today,
            today,
            "200"
        );
        var before = await factory.TenantStateAsync(tenant);

        var preview = await client.PreviewOkAsync(
            session,
            sent.Id(),
            today,
            QuoteWinRequests.Equal,
            3,
            today.Month(12)
        );

        preview.Text("contractAmount").ShouldBe("200.00");
        preview.Text("total").ShouldBe("200.00");
        preview
            .GetProperty("lines")
            .EnumerateArray()
            .Select(l => (l.Text("period"), l.Text("amount")))
            .ShouldBe([
                (today.Month(12), "66.67"),
                (today.Month(13), "66.67"),
                (today.Month(14), "66.66"),
            ]);
        await factory.ShouldBeUnchangedAsync(client, session, tenant, sent, before);
        (await client.GetJobAsync(session, sent.Id())).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetJobForQuote_ReturnsLines()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"İş Bölümü {token}");
        var today = factory.Today();
        var sent = await client.SentAsync(
            owner,
            customerId,
            $"İş {token}",
            today,
            today,
            "600.000"
        );
        var open = await client.SentAsync(owner, customerId, $"Açık {token}", today, today);
        var won = await client.WinOkAsync(owner, sent, today, QuoteWinRequests.Equal, 6);
        var notFound = await (
            await client.GetJobAsync(owner, Guid.CreateVersion7())
        ).NotFoundBodyAsync();

        foreach (
            var reader in new[]
            {
                factory.TenantA,
                factory.TenantASales,
                factory.TenantAFinance,
                factory.TenantAViewer,
            }
        )
        {
            var session = await client.TokenForAsync(factory, reader);
            var job = await client.JobOkAsync(session, sent.Id());
            job.Text("number").ShouldBe(won.Text("jobNumber"));
            job.Text("status").ShouldBe("active");
            job.Text("contractAmount").ShouldBe("600000.00");
            job.Text("wonDate").ShouldBe(today.Iso());
            job.Text("template").ShouldBe("equal_installments");
            job.GetProperty("installments").GetInt32().ShouldBe(6);
            job.Text("startPeriod").ShouldBe(today.Month());
            job.GetProperty("lines")
                .EnumerateArray()
                .Select(l => (l.Text("period"), l.Text("amount"), l.Text("status")))
                .ShouldBe(
                    Enumerable.Range(0, 6).Select(i => (today.Month(i), "100000.00", "pending"))
                );

            // İşi olmayan teklif "bulunamadı" ile aynı yanıttır.
            (await (await client.GetJobAsync(session, open.Id())).NotFoundBodyAsync()).ShouldBe(
                notFound
            );
        }
    }

    [Fact]
    public async Task ListQuotes_Won_JobNumberAndFilter()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Liste Kazan {token}", UserRole.Owner);
        var owner = await client.TokenForAsync(factory, tenant);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Liste Kazan {token}");
        var today = factory.Today();
        var sent = await client.SentAsync(
            owner,
            customerId,
            "Açık",
            today.AddDays(-4),
            today.AddDays(-4)
        );
        var lost = await client.TransitionOkAsync(
            owner,
            await client.SentAsync(owner, customerId, "Kayıp", today, today),
            "lost",
            today,
            "price"
        );
        var won = await client.WinOkAsync(
            owner,
            await client.SentAsync(
                owner,
                customerId,
                "Kazanılan",
                today.AddDays(-4),
                today.AddDays(-4)
            ),
            today
        );
        won.Text("jobNumber").ShouldBe("İŞ-001");

        var wonPage = await client.ListByStatusOkAsync(owner, "won");
        wonPage.Ids().ShouldBe([won.Id()]);
        wonPage.Items()[0].Text("jobNumber").ShouldBe("İŞ-001");
        wonPage.Items()[0].Text("status").ShouldBe("won");
        wonPage.Items()[0].Has("ageDays").ShouldBeFalse();

        var all = await client.ListByStatusOkAsync(owner, "all");
        all.Total().ShouldBe(3);
        foreach (var item in all.Items())
        {
            item.Has("jobNumber").ShouldBe(item.Id() == won.Id());
        }

        (await client.ListByStatusOkAsync(owner, "open")).Ids().ShouldBe([sent.Id()]);
        (await client.ListByStatusOkAsync(owner, "lost")).Ids().ShouldBe([lost.Id()]);
    }

    [Fact]
    public async Task Summary_WonNotOpen()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Özet Kazan {token}", UserRole.Owner);
        var owner = await client.TokenForAsync(factory, tenant);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Özet Kazan {token}");
        var today = factory.Today();
        _ = await client.SentAsync(owner, customerId, "Açık", today, today, "100");
        var big = await client.SentAsync(owner, customerId, "Büyük", today, today, "900.000");
        var revised = await client.RevisedAsync(owner, customerId, "Revize", today, today, "50");
        var before = await client.SummaryOkAsync(owner);
        before.Text("openTotal").ShouldBe("900150.00");
        before.GetProperty("openCount").GetInt32().ShouldBe(3);

        await client.WinOkAsync(owner, big, today);
        await client.WinOkAsync(owner, revised, today);

        var after = await client.SummaryOkAsync(owner);
        after.Text("openTotal").ShouldBe("100.00");
        after.GetProperty("openCount").GetInt32().ShouldBe(1);
        (await client.ListByStatusOkAsync(owner, "open")).Total().ShouldBe(1);
    }

    [GeneratedRegex("^İŞ-[0-9]{3,}$")]
    private static partial Regex JobNumberPattern();
}
