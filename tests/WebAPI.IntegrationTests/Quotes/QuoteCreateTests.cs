using System.Net;
using System.Text.Json;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>Spec 0006 — AC-1 (oluşturma), AC-3 (alan kuralları ve sınırlar), AC-4 (tutar).</summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuoteCreateTests(ApiFactory factory)
{
    [Theory]
    [InlineData("owner")]
    [InlineData("sales")]
    public async Task CreateQuote_RequiredOnly_DraftR0Numbered(string role)
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var user = role == "owner" ? factory.TenantA : factory.TenantASales;
        var session = await client.TokenForAsync(factory, user);
        var customerId = await client.CreateCustomerIdAsync(session, $"Zorunlu Müşteri {token}");
        var before = await client.ListQuotesOkAsync(session);

        var created = await client.CreateQuoteOkAsync(
            session,
            QuoteRequests.RequiredBody(customerId, $"  Zorunlu   alanlar {token} ", "15.000")
        );

        created.Text("status").ShouldBe("draft");
        created.Text("revision").ShouldBe("R0");
        created.Number().ShouldMatch($@"^TKF-{factory.Year()}-\d{{3,}}$");
        created.Text("subject").ShouldBe($"Zorunlu alanlar {token}");
        created.Text("amount").ShouldBe("15000.00");
        created.Text("amountWhole").ShouldBe("15000");
        created.GetProperty("customerId").GetGuid().ShouldBe(customerId);
        created.Text("customerTitle").ShouldBe($"Zorunlu Müşteri {token}");
        created.OptionalString("validUntil").ShouldBeNull();
        created.OptionalString("note").ShouldBeNull();

        // Listenin başında; toplam bir arttı. Aynı kullanıcının ardışık ikinci teklifi bir sonraki numara.
        var after = await client.ListQuotesOkAsync(session);
        after.Total().ShouldBe(before.Total() + 1);
        after.Ids()[0].ShouldBe(created.Id());
        var next = await client.CreateQuoteOkAsync(
            session,
            QuoteRequests.RequiredBody(customerId, $"Ardışık {token}")
        );
        Sequence(next).ShouldBe(Sequence(created) + 1);

        var stored = await client.GetQuoteOkAsync(session, created.Id());
        stored.GetRawText().ShouldBe(created.GetRawText());
    }

    [Fact]
    public async Task CreateQuote_AllFields_Saved()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Tam Müşteri {token}");
        var today = factory.Today();

        var created = await client.CreateQuoteOkAsync(
            owner,
            new Dictionary<string, object?>
            {
                ["customerId"] = customerId,
                ["subject"] = $"Tüm alanlar {token}",
                ["amount"] = "1.250.000,50",
                ["quoteDate"] = today.AddDays(-10).Iso(),
                ["validUntil"] = today.AddDays(20).Iso(),
                ["assigneeId"] = factory.TenantASales.UserId,
                ["note"] = $"  Satır bir\nSatır iki {token}  ",
            }
        );

        var stored = await client.GetQuoteOkAsync(owner, created.Id());
        foreach (var quote in new[] { created, stored })
        {
            quote.Text("status").ShouldBe("draft");
            quote.Text("revision").ShouldBe("R0");
            quote.Text("subject").ShouldBe($"Tüm alanlar {token}");
            quote.Text("amount").ShouldBe("1250000.50");
            quote.Text("amountWhole").ShouldBe("1250001");
            quote.Text("quoteDate").ShouldBe(today.AddDays(-10).Iso());
            quote.Text("validUntil").ShouldBe(today.AddDays(20).Iso());
            quote.GetProperty("assigneeId").GetGuid().ShouldBe(factory.TenantASales.UserId);
            quote.Text("assigneeName").ShouldBe(factory.TenantASales.UserName);
            quote.Text("note").ShouldBe($"Satır bir\nSatır iki {token}");
            quote.Text("customerTitle").ShouldBe($"Tam Müşteri {token}");
            quote.Version().ShouldBe(created.Version());
        }

        var page = await client.ListQuotesOkAsync(owner);
        page.Ids()[0].ShouldBe(created.Id());
    }

    [Fact]
    public async Task CreateQuote_Defaults_TodayAndCreator()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var sales = await client.TokenForAsync(factory, factory.TenantASales);
        var customerId = await client.CreateCustomerIdAsync(sales, $"Varsayılan {token}");

        var created = await client.CreateQuoteOkAsync(
            sales,
            QuoteRequests.RequiredBody(customerId, $"Varsayılanlar {token}")
        );

        created.Text("quoteDate").ShouldBe(factory.Today().Iso());
        created.GetProperty("assigneeId").GetGuid().ShouldBe(factory.TenantASales.UserId);
        created.Text("assigneeName").ShouldBe(factory.TenantASales.UserName);
    }

    public static TheoryData<string, string> InvalidCases() =>
        new()
        {
            { "customer-missing", "customerId" },
            { "subject-empty", "subject" },
            { "subject-201", "subject" },
            { "amount-zero", "amount" },
            { "amount-negative", "amount" },
            { "amount-3-decimals", "amount" },
            { "amount-over-max", "amount" },
            { "amount-foreign-format", "amount" },
            { "amount-empty", "amount" },
            { "quote-date-tomorrow", "quoteDate" },
            { "valid-until-before-quote-date", "validUntil" },
            { "assignee-finance", "assigneeId" },
            { "assignee-viewer", "assigneeId" },
            { "note-2001", "note" },
        };

    /// <summary>AC-3 (oluşturma) ve AC-5 (aynı kurallar düzenlemede): her reddedilen giriş, alanında.</summary>
    [Theory]
    [MemberData(nameof(InvalidCases))]
    public async Task CreateQuote_InvalidField_RejectedWithFieldError(string rule, string field)
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Hatalı Müşteri {token}");
        var today = factory.Today();
        var secret = $"Zebercet {token}";
        var valid = QuoteRequests
            .RequiredBody(customerId, $"Geçerli konu {token}")
            .With("quoteDate", today.Iso());
        var invalid = rule switch
        {
            "customer-missing" => valid.With("customerId", Guid.Empty),
            "subject-empty" => valid.With("subject", "   "),
            "subject-201" => valid.With("subject", secret + new string('k', 201 - secret.Length)),
            "amount-zero" => valid.With("amount", "0"),
            "amount-negative" => valid.With("amount", "-1.250,00"),
            "amount-3-decimals" => valid.With("amount", "1.250,505"),
            "amount-over-max" => valid.With("amount", "1.000.000.000.000,00"),
            "amount-foreign-format" => valid.With("amount", "1,250,000.50"),
            "amount-empty" => valid.With("amount", " "),
            "quote-date-tomorrow" => valid.With("quoteDate", today.AddDays(1).Iso()),
            "valid-until-before-quote-date" => valid.With("validUntil", today.AddDays(-1).Iso()),
            "assignee-finance" => valid.With("assigneeId", factory.TenantAFinance.UserId),
            "assignee-viewer" => valid.With("assigneeId", factory.TenantAViewer.UserId),
            "note-2001" => valid.With("note", secret + new string('n', 2001 - secret.Length)),
            _ => throw new ArgumentOutOfRangeException(nameof(rule)),
        };

        // Oluşturma.
        using (var rejected = await client.CreateQuoteAsync(owner, invalid))
        {
            await ShouldBeFieldErrorAsync(rejected, field, secret);
        }

        (await client.ListQuotesOkAsync(owner, search: token)).Total().ShouldBe(0);

        // Düzenleme: aynı kural, kayıtlı teklif değişmez.
        var existing = await client.CreateQuoteOkAsync(owner, valid);
        var update = new Dictionary<string, object?>(invalid, StringComparer.Ordinal)
        {
            ["quoteDate"] = invalid["quoteDate"],
            ["assigneeId"] = invalid.GetValueOrDefault("assigneeId") ?? factory.TenantA.UserId,
            ["version"] = existing.Version(),
        };
        using (var rejected = await client.UpdateQuoteAsync(owner, existing.Id(), update))
        {
            await ShouldBeFieldErrorAsync(rejected, field, secret);
        }

        var stored = await client.GetQuoteOkAsync(owner, existing.Id());
        stored.GetRawText().ShouldBe(existing.GetRawText());
        (await client.ListQuotesOkAsync(owner, search: token)).Total().ShouldBe(1);
    }

    [Fact]
    public async Task CreateQuote_Boundaries_Accepted()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var sales = await client.TokenForAsync(factory, factory.TenantASales);
        var customerId = await client.CreateCustomerIdAsync(sales, $"Sınır Müşteri {token}");
        var today = factory.Today();
        var subject = $"Sınır {token} ";
        subject += new string('s', 200 - subject.Length);
        var note = new string('n', 2000);

        foreach (
            var (amount, invariant, whole) in new[]
            {
                ("0,01", "0.01", "0"),
                ("999.999.999.999,99", "999999999999.99", "1000000000000"),
            }
        )
        {
            var created = await client.CreateQuoteOkAsync(
                sales,
                QuoteRequests
                    .RequiredBody(customerId, subject, amount)
                    .With("quoteDate", today.Iso())
                    .With("validUntil", today.Iso())
                    .With("note", note)
            );

            var stored = await client.GetQuoteOkAsync(sales, created.Id());
            stored.Text("subject").ShouldBe(subject);
            stored.Text("subject").Length.ShouldBe(200);
            stored.Text("amount").ShouldBe(invariant);
            stored.Text("amountWhole").ShouldBe(whole);
            stored.Text("quoteDate").ShouldBe(today.Iso());
            stored.Text("validUntil").ShouldBe(today.Iso());
            stored.Text("note").ShouldBe(note);
        }

        // Geçmiş teklif tarihi serbesttir; tr-TR'nin ayraçsız ve tek ondalıklı yazımı kabul edilir.
        var past = await client.CreateQuoteOkAsync(
            sales,
            QuoteRequests
                .RequiredBody(customerId, $"Geçmiş {token}", "1250000,5")
                .With("quoteDate", new DateOnly(2020, 2, 29).Iso())
        );
        past.Text("quoteDate").ShouldBe("2020-02-29");
        past.Text("amount").ShouldBe("1250000.50");
        (await client.ListQuotesOkAsync(sales, search: token)).Total().ShouldBe(3);
    }

    [Fact]
    public async Task CreateQuote_Amount_StoredExactAndRounded()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Tutar Müşteri {token}");

        var up = await client.CreateQuoteOkAsync(
            owner,
            QuoteRequests.RequiredBody(customerId, $"Yukarı {token}", "1.250.000,50")
        );
        var down = await client.CreateQuoteOkAsync(
            owner,
            QuoteRequests.RequiredBody(customerId, $"Aşağı {token}", "1.250.000,49")
        );

        var page = await client.ListQuotesOkAsync(owner, search: token);
        var listed = page.Items().ToDictionary(q => q.Id());
        foreach (
            var (quote, amount, whole) in new[]
            {
                (up, "1250000.50", "1250001"),
                (down, "1250000.49", "1250000"),
            }
        )
        {
            foreach (
                var view in new[]
                {
                    quote,
                    await client.GetQuoteOkAsync(owner, quote.Id()),
                    listed[quote.Id()],
                }
            )
            {
                view.Text("amount").ShouldBe(amount);
                view.Text("amountWhole").ShouldBe(whole);
            }
        }

        // Okunan tutar forma tr-TR olarak döner ve aynen geri kaydedilir (kuruş kaybı yok).
        var resaved = await client.UpdateQuoteOkAsync(
            owner,
            up.Id(),
            QuoteRequests.UpdateBodyFrom(up)
        );
        resaved.Text("amount").ShouldBe("1250000.50");
        resaved.Text("amountWhole").ShouldBe("1250001");
    }

    private static int Sequence(JsonElement quote) =>
        int.Parse(quote.Number().Split('-')[2], System.Globalization.CultureInfo.InvariantCulture);

    private static async Task ShouldBeFieldErrorAsync(
        HttpResponseMessage response,
        string field,
        string secret
    )
    {
        var body = await response.Content.ReadAsStringAsync();
        var problem = await response.ShouldBeProblemAsync(
            HttpStatusCode.BadRequest,
            "request.validation_failed"
        );
        var errors = problem.GetProperty("errors");
        errors.EnumerateObject().Select(e => e.Name).ShouldBe([field]);
        var messages = errors.GetProperty(field).EnumerateArray().Select(m => m.GetString()!);
        messages.ShouldNotBeEmpty();
        messages.ShouldAllBe(m => m.Length > 0);
        body.ShouldNotContain(secret, Case.Insensitive);
    }
}
