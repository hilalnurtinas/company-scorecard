using System.Net;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0008 — AC-7 (geçerli tutar son gönderilmiş sürümün tutarı; taslak tutarı toplamlara girmez),
/// AC-8 (yaş ilk gönderimden), AC-11 (Sürümler: liste ve tek sürüm), AC-13 (liste satırı ve arama geçerli
/// sürümde). Özet sınayan testler kendi kurumlarında çalışır.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuoteRevisionReadTests(ApiFactory factory)
{
    [Fact]
    public async Task CurrentAmount_DraftRevisionNotCounted()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Geçerli Tutar {token}", UserRole.Sales);
        var session = await client.TokenForAsync(factory, tenant);
        var customerId = await client.CreateCustomerIdAsync(session, "Geçerli Tutar Müşteri");
        var today = factory.Today();
        var revised = await client.RevisedAsync(
            session,
            customerId,
            "Ofis elektrik tesisatı",
            today.AddDays(-3),
            today,
            "100.000"
        );

        var draft = await client.UpdateRevisionOkAsync(
            session,
            revised,
            "Ofis elektrik tesisatı",
            "120.000"
        );

        var summary = await client.SummaryOkAsync(session);
        summary.Text("openTotal").ShouldBe("100000.00");
        summary.Text("openTotalWhole").ShouldBe("100000");
        summary.GetProperty("openCount").GetInt32().ShouldBe(1);
        var row = (await client.ListQuotesOkAsync(session)).Items().Single();
        row.Text("amount").ShouldBe("100000.00");
        row.Text("amountWhole").ShouldBe("100000");
        row.Text("currentRevision").ShouldBe("R0");
        row.Draft().Text("revision").ShouldBe("R1");
        row.Draft().Text("amount").ShouldBe("120000.00");
        row.Draft().Text("amountWhole").ShouldBe("120000");
        (await client.GetQuoteOkAsync(session, revised.Id()))
            .GetRawText()
            .ShouldBe(draft.GetRawText());
        draft.Text("amount").ShouldBe("100000.00");

        // "Açık" süzgeci REVİZYONDA'yı içerir; ayrı REVİZYONDA seçeneği yoktur (plan R5).
        (await client.ListByStatusOkAsync(session, "open")).Ids().ShouldBe([revised.Id()]);
        (await client.ListByStatusOkAsync(session, "sent")).Total().ShouldBe(0);
        using var response = await client.ListByStatusAsync(session, "revised");
        await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "request.validation_failed");
    }

    [Fact]
    public async Task CurrentAmount_SentRevisionCounted_ClosedExcluded()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Gönderilen Tutar {token}", UserRole.Owner);
        var session = await client.TokenForAsync(factory, tenant);
        var customerId = await client.CreateCustomerIdAsync(session, "Gönderilen Tutar Müşteri");
        var today = factory.Today();
        var revised = await client.RevisedAsync(
            session,
            customerId,
            "Kapanacak",
            today.AddDays(-3),
            today,
            "100.000"
        );
        var draft = await client.UpdateRevisionOkAsync(session, revised, "Kapanacak", "120.000");

        var sent = await client.SendRevisionOkAsync(session, draft, today);

        (await client.SummaryOkAsync(session)).Text("openTotal").ShouldBe("120000.00");
        (await client.ListQuotesOkAsync(session))
            .Items()
            .Single()
            .Text("amount")
            .ShouldBe("120000.00");
        sent.Text("amount").ShouldBe("120000.00");

        // İkinci teklif REVİZYONDA'yken vazgeçilir; ilki kaybedilir: ikisi de toplamdan çıkar.
        var other = await client.RevisedAsync(
            session,
            customerId,
            "Vazgeçilecek",
            today.AddDays(-1),
            today,
            "50.000,50"
        );
        (await client.SummaryOkAsync(session)).Text("openTotal").ShouldBe("170000.50");
        _ = await client.TransitionOkAsync(session, other, "abandoned", today);
        var r2 = await client.OpenRevisionOkAsync(session, sent, today);
        r2 = await client.UpdateRevisionOkAsync(session, r2, "Kapanacak", "150.000");
        (await client.SummaryOkAsync(session)).Text("openTotal").ShouldBe("120000.00");
        _ = await client.TransitionOkAsync(session, r2, "lost", today, "price");

        var summary = await client.SummaryOkAsync(session);
        summary.Text("openTotal").ShouldBe("0.00");
        summary.GetProperty("openCount").GetInt32().ShouldBe(0);
        summary.Has("averageAgeDays").ShouldBeFalse();
        var lost = await client.GetQuoteOkAsync(session, sent.Id());
        lost.Text("amount").ShouldBe("120000.00");
        lost.Has("draftRevision").ShouldBeFalse();
    }

    [Fact]
    public async Task Age_FromFirstSend_AfterRevision()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Revizyon Yaşı {token}", UserRole.Sales);
        var session = await client.TokenForAsync(factory, tenant);
        var customerId = await client.CreateCustomerIdAsync(session, "Yaş Müşteri");
        var today = factory.Today();

        // R0 bugünden 7 gün önce, R1 3 gün önce gönderilir: yaş 7.
        var revised = await client.RevisedAsync(
            session,
            customerId,
            "Yaş",
            today.AddDays(-7),
            today.AddDays(-4)
        );
        revised.GetProperty("ageDays").GetInt32().ShouldBe(7);
        var r1 = await client.SendRevisionOkAsync(session, revised, today.AddDays(-3));

        r1.Text("sentDate").ShouldBe(today.AddDays(-3).Iso());
        r1.GetProperty("ageDays").GetInt32().ShouldBe(7);
        (await client.ListQuotesOkAsync(session))
            .Items()
            .Single()
            .GetProperty("ageDays")
            .GetInt32()
            .ShouldBe(7);
        (await client.SummaryOkAsync(session)).GetProperty("averageAgeDays").GetInt32().ShouldBe(7);
        var r2 = await client.OpenRevisionOkAsync(session, r1, today);
        r2.GetProperty("ageDays").GetInt32().ShouldBe(7);
    }

    [Fact]
    public async Task QuoteRevisions_List_And_Single()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Sürümler {token}");
        var today = factory.Today();
        var draft = await client.CreateQuoteOkAsync(
            owner,
            QuoteRequests
                .RequiredBody(customerId, $"R0 konu {token}", "90.000")
                .With("quoteDate", today.AddDays(-9).Iso())
                .With("validUntil", today.AddDays(21).Iso())
                .With("note", "R0 notu")
        );

        // TASLAK teklifin tek sürümü taslaktır.
        (await client.RevisionsOkAsync(owner, draft.Id()))
            .Select(r => (r.Text("revision"), r.Text("state")))
            .ShouldBe([("R0", "draft")]);

        var sent = await client.TransitionOkAsync(owner, draft, "sent", today.AddDays(-9));
        var r1 = await client.OpenRevisionOkAsync(owner, sent, today);
        r1 = await client.UpdateRevisionOkAsync(
            owner,
            r1,
            $"R1 konu {token}",
            "100.000",
            null,
            "R1 notu"
        );
        var r1Sent = await client.SendRevisionOkAsync(owner, r1, today.AddDays(-5));
        var r2 = await client.OpenRevisionOkAsync(owner, r1Sent, today);
        r2 = await client.UpdateRevisionOkAsync(owner, r2, $"R2 konu {token}", "120.000,40");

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
            var revisions = await client.RevisionsOkAsync(session, sent.Id());
            revisions.Select(r => r.Text("revision")).ShouldBe(["R0", "R1", "R2"]);
            revisions.Select(r => r.Text("state")).ShouldBe(["sent", "sent", "draft"]);
            revisions
                .Select(r => r.Text("amount"))
                .ShouldBe(["90000.00", "100000.00", "120000.40"]);
            revisions[2].Text("amountWhole").ShouldBe("120000");
            revisions
                .Select(r => r.Text("subject"))
                .ShouldBe([$"R0 konu {token}", $"R1 konu {token}", $"R2 konu {token}"]);
            revisions[0].Text("sentDate").ShouldBe(today.AddDays(-9).Iso());
            revisions[1].Text("sentDate").ShouldBe(today.AddDays(-5).Iso());
            revisions[2].Has("sentDate").ShouldBeFalse();
            revisions[0].Text("validUntil").ShouldBe(today.AddDays(21).Iso());
            revisions[0].Text("note").ShouldBe("R0 notu");
            revisions[1].Text("note").ShouldBe("R1 notu");
            revisions[2].Has("note").ShouldBeFalse();
            for (var no = 0; no < 3; no++)
            {
                (await client.RevisionOkAsync(session, sent.Id(), no))
                    .GetRawText()
                    .ShouldBe(revisions[no].GetRawText());
            }
        }

        // Olmayan sürüm, olmayan teklifle aynı "bulunamadı"dır.
        var notFound = await (
            await client.GetRevisionsAsync(owner, Guid.CreateVersion7())
        ).NotFoundBodyAsync();
        foreach (var no in new[] { 3, 99, -1 })
        {
            (
                await (await client.GetRevisionAsync(owner, sent.Id(), no)).NotFoundBodyAsync()
            ).ShouldBe(notFound);
        }

        (
            await (
                await client.GetRevisionAsync(owner, Guid.CreateVersion7(), 0)
            ).NotFoundBodyAsync()
        ).ShouldBe(notFound);
    }

    [Fact]
    public async Task ListQuotes_Revised_CurrentAndDraft()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Liste Satırı {token}");
        var today = factory.Today();
        var revised = await client.RevisedAsync(
            owner,
            customerId,
            $"Liste R0 {token}",
            today.AddDays(-9),
            today,
            "90.000"
        );
        revised = await client.UpdateRevisionOkAsync(
            owner,
            revised,
            $"Liste R1 {token}",
            "100.000"
        );
        var r1Sent = await client.SendRevisionOkAsync(owner, revised, today.AddDays(-4));
        var r2 = await client.OpenRevisionOkAsync(owner, r1Sent, today);
        _ = await client.UpdateRevisionOkAsync(owner, r2, $"Liste R2 {token}", "120.000");
        var sentOnly = await client.SentAsync(owner, customerId, $"Liste G {token}", today, today);

        var items = (await client.ListQuotesOkAsync(owner, customerId: customerId)).Items();

        var row = items.Single(i => i.Id() == revised.Id());
        row.Text("status").ShouldBe("revised");
        row.Text("revision").ShouldBe("R1");
        row.Text("currentRevision").ShouldBe("R1");
        row.Text("subject").ShouldBe($"Liste R1 {token}");
        row.Text("amount").ShouldBe("100000.00");
        row.Text("sentDate").ShouldBe(today.AddDays(-4).Iso());
        row.GetProperty("ageDays").GetInt32().ShouldBe(9);
        row.Draft().Text("revision").ShouldBe("R2");
        row.Draft().Text("amount").ShouldBe("120000.00");
        row.Draft().Text("amountWhole").ShouldBe("120000");

        var plain = items.Single(i => i.Id() == sentOnly.Id());
        plain.Text("revision").ShouldBe("R0");
        plain.Text("currentRevision").ShouldBe("R0");
        plain.Has("draftRevision").ShouldBeFalse();
    }

    [Fact]
    public async Task ListQuotes_Search_CurrentSubjectOnly()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Arama Revize {token}");
        var today = factory.Today();
        var oldWord = $"Gölgeli{token}";
        var newWord = $"Işıklı{token}";
        var revised = await client.RevisedAsync(
            owner,
            customerId,
            $"Çatı {oldWord}",
            today.AddDays(-2),
            today
        );
        revised = await client.UpdateRevisionOkAsync(owner, revised, $"Çatı {newWord}", "1");

        // Taslak konusu aranmaz; geçerli sürümün konusu aranır (Türkçe karaktere duyarsız).
        (await client.ListQuotesOkAsync(owner, $"golgeli{token}")).Ids().ShouldBe([revised.Id()]);
        (await client.ListQuotesOkAsync(owner, $"isikli{token}")).Total().ShouldBe(0);

        _ = await client.SendRevisionOkAsync(owner, revised, today);

        (await client.ListQuotesOkAsync(owner, $"ISIKLI{token}")).Ids().ShouldBe([revised.Id()]);
        (await client.ListQuotesOkAsync(owner, $"golgeli{token}")).Total().ShouldBe(0);
        (await client.ListByStatusOkAsync(owner, "open", search: newWord))
            .Ids()
            .ShouldBe([revised.Id()]);
    }
}
