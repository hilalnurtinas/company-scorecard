using System.Diagnostics;
using System.Net;
using System.Text.Json;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using UglyToad.PdfPig;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0027 — AC-1 (geçerli sürüm), AC-2 (eski sürüm kendi değerleriyle), AC-3 (gönderilmemiş sürüm filigranlı ve
/// <c>-TASLAK</c>), AC-4 (kapalı teklifler; durum, kayıp nedeni, iş numarası yazmaz), AC-6 (tutar biçimi), AC-7
/// (iletişim/sorumlu yok, olay yok, loglarda içerik yok), AC-8 (dört rol, değişiklik yok, oturumsuz, başka kurum ve
/// olmayan sürüm), AC-10 (&lt; 3 sn). Belge PdfPig ile okunur. Her test kendi kurumunda çalışır.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuotePdfTests(ApiFactory factory)
{
    private sealed record Pdf(
        string FileName,
        string Text,
        string Watermark,
        int Pages,
        string ContentType
    );

    private static string Date(DateOnly date) =>
        date.ToString("dd.MM.yyyy", System.Globalization.CultureInfo.InvariantCulture);

    private static Task<HttpResponseMessage> GetPdfAsync(
        HttpClient client,
        string? token,
        Guid id,
        int no
    ) =>
        client.SendAsync(
            HttpMethod.Get,
            $"{QuoteRequests.BasePath}/{id}/revisions/{no}/pdf",
            token
        );

    private static async Task<Pdf> PdfOkAsync(HttpClient client, string token, Guid id, int no)
    {
        using var response = await GetPdfAsync(client, token, id, no);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var bytes = await response.Content.ReadAsByteArrayAsync();
        using var pdf = PdfDocument.Open(bytes);
        var page = pdf.GetPage(1);
        var text = string.Join(
            " ",
            page.GetWords().Where(w => w.Letters.All(l => l.PointSize < 50)).Select(w => w.Text)
        );
        var watermark = string.Concat(
            page.Letters.Where(l => l.PointSize >= 50).Select(l => l.Value)
        );
        return new Pdf(
            response.Content.Headers.ContentDisposition?.FileName?.Trim('"') ?? "",
            text,
            watermark,
            pdf.NumberOfPages,
            response.Content.Headers.ContentType?.MediaType ?? ""
        );
    }

    private async Task<(
        HttpClient Client,
        TestTenant Owner,
        string Session,
        Guid Customer,
        DateOnly Today
    )> TenantAsync(string name)
    {
        var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await factory.AddTenantAsync($"{name} {token}", UserRole.Owner);
        var session = await client.TokenForAsync(factory, owner);
        var customer = (
            await client.CreateCustomerOkAsync(
                session,
                new
                {
                    title = "Çağrı Işıklı İnşaat Ürün Şti.",
                    contactName = "Gülşen Işık",
                    email = "gulsen@cagri-insaat.example",
                    phone = "+90 532 555 01 02",
                }
            )
        ).Id();
        return (client, owner, session, customer, factory.Today());
    }

    [Fact]
    public async Task Current_sent_revision_downloads_with_its_values_and_no_watermark()
    {
        var (client, owner, session, customer, today) = await TenantAsync("PDF Geçerli");
        using var disposeClient = client;
        var draft = await client.CreateQuoteOkAsync(
            session,
            QuoteRequests
                .RequiredBody(customer, "Güneş paneli R0", "90.000")
                .With("quoteDate", today.AddDays(-9).Iso())
        );
        var sent = await client.TransitionOkAsync(session, draft, "sent", today.AddDays(-9));
        var r1 = await client.OpenRevisionOkAsync(session, sent, today);
        r1 = await client.UpdateRevisionOkAsync(
            session,
            r1,
            "Güneş paneli R1",
            "1.250.000,50",
            today.AddDays(30),
            "R1 notu: montaj dahil"
        );
        _ = await client.SendRevisionOkAsync(session, r1, today);

        var pdf = await PdfOkAsync(client, session, sent.Id(), 1);

        pdf.ContentType.ShouldBe("application/pdf");
        pdf.FileName.ShouldBe($"{sent.Text("number")}-R1.pdf");
        pdf.Pages.ShouldBe(1);
        pdf.Watermark.ShouldBeEmpty();
        pdf.Text.ShouldContain(
            owner.OrganizationName.ToUpper(new System.Globalization.CultureInfo("tr-TR"))
        );
        pdf.Text.ShouldContain($"{sent.Text("number")} · R1");
        pdf.Text.ShouldContain("Güneş paneli R1", Case.Sensitive);
        // VERIFY 1 F-1: tutar R1'in, R0'ın değil (para, hassas alan 2).
        pdf.Text.ShouldContain("₺1.250.000,50 KDV hariç", Case.Sensitive);
        pdf.Text.ShouldNotContain("90.000");
        // Teklif tarihi teklif düzeyindedir: R1, R0'ın tarihini taşır ve revizyonda değişmez (spec 0008).
        pdf.Text.ShouldContain($"Teklif tarihi {Date(today.AddDays(-9))}", Case.Sensitive);
        pdf.Text.ShouldContain(Date(today.AddDays(30)));
        pdf.Text.ShouldContain("R1 notu: montaj dahil", Case.Sensitive);
        pdf.Text.ShouldNotContain("R0");
        pdf.Text.ShouldContain($"Oluşturulma: {Date(today)}");
    }

    [Fact]
    public async Task Older_revision_carries_its_own_values()
    {
        var (client, _, session, customer, today) = await TenantAsync("PDF Eski");
        using var disposeClient = client;
        var draft = await client.CreateQuoteOkAsync(
            session,
            QuoteRequests
                .RequiredBody(customer, "Eski sürüm konusu", "90.000")
                .With("quoteDate", today.AddDays(-9).Iso())
                .With("validUntil", today.AddDays(5).Iso())
                .With("note", "R0 notu")
        );
        var sent = await client.TransitionOkAsync(session, draft, "sent", today.AddDays(-9));
        var r1 = await client.OpenRevisionOkAsync(session, sent, today);
        r1 = await client.UpdateRevisionOkAsync(
            session,
            r1,
            "Yeni sürüm konusu",
            "120.000",
            null,
            "R1 notu"
        );
        _ = await client.SendRevisionOkAsync(session, r1, today);

        var pdf = await PdfOkAsync(client, session, sent.Id(), 0);

        pdf.FileName.ShouldBe($"{sent.Text("number")}-R0.pdf");
        pdf.Watermark.ShouldBeEmpty();
        pdf.Text.ShouldContain("Eski sürüm konusu");
        pdf.Text.ShouldContain("₺90.000,00");
        pdf.Text.ShouldContain(Date(today.AddDays(-9)));
        pdf.Text.ShouldContain(Date(today.AddDays(5)));
        pdf.Text.ShouldContain("R0 notu");
        pdf.Text.ShouldNotContain("Yeni sürüm konusu");
        pdf.Text.ShouldNotContain("120.000");
        pdf.Text.ShouldNotContain("R1 notu");
    }

    [Fact]
    public async Task Unsent_revision_is_watermarked_and_named_taslak()
    {
        var (client, _, session, customer, today) = await TenantAsync("PDF Taslak");
        using var disposeClient = client;

        // TASLAK teklifin R0'ı.
        var draft = await client.DraftAsync(session, customer, "Taslak teklif", today);
        var draftPdf = await PdfOkAsync(client, session, draft.Id(), 0);
        draftPdf.FileName.ShouldBe($"{draft.Text("number")}-R0-TASLAK.pdf");
        draftPdf.Watermark.ShouldBe("TASLAK");

        // REVİZYONDA teklifin açık revizyonu taslak; gönderilmiş R0 değil.
        var revised = await client.RevisedAsync(session, customer, "Revizyonda", today, today);
        (await PdfOkAsync(client, session, revised.Id(), 1)).Watermark.ShouldBe("TASLAK");
        (await PdfOkAsync(client, session, revised.Id(), 1)).FileName.ShouldEndWith(
            "-R1-TASLAK.pdf"
        );
        (await PdfOkAsync(client, session, revised.Id(), 0)).Watermark.ShouldBeEmpty();

        // Kapalı teklifin hiç gönderilmemiş sürümü de taslaktır (plan 0027 R2).
        var abandoned = await client.DraftAsync(session, customer, "Kapanan konu D", today);
        _ = await client.TransitionOkAsync(session, abandoned, "abandoned", today);
        var abandonedPdf = await PdfOkAsync(client, session, abandoned.Id(), 0);
        abandonedPdf.Watermark.ShouldBe("TASLAK");
        abandonedPdf.Text.ShouldNotContain("VAZGEÇ");
    }

    [Fact]
    public async Task Closed_quotes_download_without_status_reason_or_job()
    {
        var (client, _, session, customer, today) = await TenantAsync("PDF Kapalı");
        using var disposeClient = client;
        var won = await client.SentAsync(
            session,
            customer,
            "Kapanan konu A",
            today.AddDays(-2),
            today.AddDays(-2)
        );
        var job = await client.WinOkAsync(session, won, today);
        var lost = await client.SentAsync(session, customer, "Kapanan konu B", today, today);
        _ = await client.TransitionOkAsync(
            session,
            lost,
            "lost",
            today,
            "price",
            "Rakip fiyatı düşük"
        );
        var abandoned = await client.SentAsync(session, customer, "Kapanan konu C", today, today);
        _ = await client.TransitionOkAsync(session, abandoned, "abandoned", today);

        foreach (var quote in new[] { won, lost, abandoned })
        {
            var pdf = await PdfOkAsync(client, session, quote.Id(), 0);
            pdf.Watermark.ShouldBeEmpty();
            foreach (
                var hidden in new[]
                {
                    "KAZANIL",
                    "KAYBED",
                    "VAZGEÇ",
                    "Fiyat",
                    "Rakip",
                    "İŞ-",
                    job.Text("jobNumber"),
                }
            )
            {
                pdf.Text.ShouldNotContain(hidden, Case.Insensitive);
            }
        }
    }

    [Fact]
    public async Task Amount_is_formatted_with_symbol_and_kdv_haric()
    {
        var (client, _, session, customer, today) = await TenantAsync("PDF Tutar");
        using var disposeClient = client;
        var quote = await client.DraftAsync(session, customer, "Tutar biçimi", today, "1250000,5");

        var pdf = await PdfOkAsync(client, session, quote.Id(), 0);

        pdf.Text.ShouldContain("₺1.250.000,50 KDV hariç", Case.Sensitive);
        pdf.Text.ShouldContain("Çağrı Işıklı İnşaat Ürün Şti.", Case.Sensitive);
    }

    [Fact]
    public async Task Document_has_no_contact_or_assignee_and_writes_no_event_or_pii_log()
    {
        var (client, owner, session, customer, today) = await TenantAsync("PDF Gizlilik");
        using var disposeClient = client;
        var subject = $"Gizli konu {CustomerRequests.NewToken()}";
        var note = $"Gizli not {CustomerRequests.NewToken()}";
        var quote = await client.CreateQuoteOkAsync(
            session,
            QuoteRequests.RequiredBody(customer, subject, "77.777,77").With("note", note)
        );
        var events = await factory.EventCountAsync(owner);
        var logsBefore = factory.CapturedLogs.Count;

        var pdf = await PdfOkAsync(client, session, quote.Id(), 0);
        using var missing = await GetPdfAsync(client, session, quote.Id(), 7);
        _ = await missing.NotFoundBodyAsync();

        // Kurum adı rastgele bir hex kimlik taşır (ör. "5A532C225F") ve PDF'te görünür; telefon parçası "532" ararken
        // yalnız bu kimlik metinden çıkarılır — yanlış kırmızı vermez, iddia zayıflamaz (PR #47 CI).
        var organizationToken = owner.OrganizationName.Split(' ')[^1];
        var text = pdf.Text.Replace(
            organizationToken,
            string.Empty,
            StringComparison.OrdinalIgnoreCase
        );
        foreach (
            var hidden in new[] { "gulsen@", "+90", "532", "Gülşen", owner.UserName, owner.Email }
        )
        {
            text.ShouldNotContain(hidden);
        }
        (await factory.EventCountAsync(owner)).ShouldBe(events);
        var logs = factory.CapturedLogs.Skip(logsBefore).ToList();
        foreach (var secret in new[] { subject, note, "Çağrı Işıklı", "77.777", "77777" })
        {
            logs.ShouldNotContain(line => line.Contains(secret, StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task All_roles_download_without_changing_the_quote()
    {
        using var client = factory.CreateClient();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customer = await client.CreateCustomerIdAsync(
            owner,
            $"PDF Roller {CustomerRequests.NewToken()}"
        );
        var today = factory.Today();
        var quote = await client.SentAsync(owner, customer, "Roller", today, today);
        var before = (await factory.RevisionRowsAsync(factory.TenantA, quote.Id())).Snapshot();
        var raw = (await client.GetQuoteOkAsync(owner, quote.Id())).GetRawText();
        var events = await factory.EventCountAsync(factory.TenantA);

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
            (await PdfOkAsync(client, session, quote.Id(), 0)).Pages.ShouldBe(1);
        }

        (await factory.RevisionRowsAsync(factory.TenantA, quote.Id())).Snapshot().ShouldBe(before);
        (await client.GetQuoteOkAsync(owner, quote.Id())).GetRawText().ShouldBe(raw);
        (await factory.EventCountAsync(factory.TenantA)).ShouldBe(events);
    }

    [Fact]
    public async Task Anonymous_is_rejected()
    {
        using var client = factory.CreateClient();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customer = await client.CreateCustomerIdAsync(
            owner,
            $"PDF Anonim {CustomerRequests.NewToken()}"
        );
        var quote = await client.DraftAsync(owner, customer, "Anonim", factory.Today());

        using var response = await GetPdfAsync(client, null, quote.Id(), 0);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType?.MediaType.ShouldNotBe("application/pdf");
    }

    [Fact]
    public async Task Other_org_and_missing_revision_are_not_found()
    {
        using var client = factory.CreateClient();
        var tenantB = await client.TokenForAsync(factory, factory.TenantB);
        var bCustomer = await client.CreateCustomerIdAsync(
            tenantB,
            $"Gizli B PDF {CustomerRequests.NewToken()}"
        );
        var today = factory.Today();
        var bQuote = await client.SentAsync(tenantB, bCustomer, "Gizli B PDF", today, today);
        var tenantA = await client.TokenForAsync(factory, factory.TenantA);
        var aCustomer = await client.CreateCustomerIdAsync(
            tenantA,
            $"A PDF {CustomerRequests.NewToken()}"
        );
        var aQuote = await client.DraftAsync(tenantA, aCustomer, "A PDF", today);

        using var random = await GetPdfAsync(client, tenantA, Guid.CreateVersion7(), 0);
        var notFound = await random.NotFoundBodyAsync();
        foreach (var (id, no) in new[] { (bQuote.Id(), 0), (aQuote.Id(), 1), (aQuote.Id(), -1) })
        {
            using var response = await GetPdfAsync(client, tenantA, id, no);
            (await response.NotFoundBodyAsync()).ShouldBe(notFound);
        }
    }

    [Fact]
    public async Task Document_downloads_under_three_seconds()
    {
        var (client, _, session, customer, _) = await TenantAsync("PDF Hız");
        using var disposeClient = client;
        var quote = await client.CreateQuoteOkAsync(
            session,
            QuoteRequests
                .RequiredBody(customer, new string('Ş', 200), "999.999.999.999,99")
                .With("note", new string('ğ', 2000))
        );
        // Bu teklifin ilk belgesi ölçülür (önbellek yok: belge saklanmaz).
        var watch = Stopwatch.StartNew();
        var pdf = await PdfOkAsync(client, session, quote.Id(), 0);
        watch.Stop();

        pdf.Pages.ShouldBe(1);
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(3));
    }
}
