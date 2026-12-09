using System.Net;
using System.Text.Json;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0008 — AC-1 (revize et: kopya, boşluksuz numara; GÖNDERİLDİ dışından reddedilir), AC-2 (taslak
/// sürüm alanları düzenlenir, teklif alanları reddedilir, önceki sürümler değişmez), AC-3 (revizyon
/// gönderilir ve donar, tarih kuralları), AC-4 (REVİZYONDA kapanır, taslak gönderilmedi kalır), AC-5
/// (geçersiz geçişler), AC-9 (eşzamanlılık); plan A-5 (açma tarihi yalnız "bugünden ileri olamaz").
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuoteRevisionTests(ApiFactory factory)
{
    [Fact]
    public async Task OpenRevision_Sent_RevisedWithCopy()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var today = factory.Today();

        foreach (var user in new[] { factory.TenantA, factory.TenantASales })
        {
            var session = await client.TokenForAsync(factory, user);
            var customerId = await client.CreateCustomerIdAsync(
                session,
                $"Revize Müşteri {user.Role} {token}"
            );
            var draft = await client.CreateQuoteOkAsync(
                session,
                QuoteRequests
                    .RequiredBody(customerId, $"Revize {user.Role} {token}", "100.000,50")
                    .With("quoteDate", today.AddDays(-6).Iso())
                    .With("validUntil", today.AddDays(20).Iso())
                    .With("note", $"Revize notu {token}")
            );
            var sent = await client.TransitionOkAsync(session, draft, "sent", today.AddDays(-5));
            var summaryBefore = await client.SummaryOkAsync(session, customerId);
            factory.Clock.Advance(TimeSpan.FromSeconds(10));

            var revised = await client.OpenRevisionOkAsync(session, sent, today);

            revised.Text("status").ShouldBe("revised");
            revised.Text("revision").ShouldBe("R0");
            revised.Text("currentRevision").ShouldBe("R0");
            revised.Text("amount").ShouldBe("100000.50");
            revised.Text("subject").ShouldBe(sent.Text("subject"));
            revised.Text("sentDate").ShouldBe(today.AddDays(-5).Iso());
            revised.Draft().Text("revision").ShouldBe("R1");
            revised.Draft().Text("amount").ShouldBe("100000.50");
            revised.Draft().Text("amountWhole").ShouldBe("100001");
            revised.Version().ShouldNotBe(sent.Version());
            revised
                .GetProperty("updatedAt")
                .GetDateTimeOffset()
                .ShouldBeGreaterThan(sent.GetProperty("updatedAt").GetDateTimeOffset());
            (await client.GetQuoteOkAsync(session, sent.Id()))
                .GetRawText()
                .ShouldBe(revised.GetRawText());

            // Yeni taslak sürüm son gönderilmiş sürümün kopyasıdır.
            var revisions = await client.RevisionsOkAsync(session, sent.Id());
            revisions.Select(r => r.Text("revision")).ShouldBe(["R0", "R1"]);
            revisions.Select(r => r.Text("state")).ShouldBe(["sent", "draft"]);
            foreach (
                var field in new[] { "subject", "amount", "amountWhole", "validUntil", "note" }
            )
            {
                revisions[1].Text(field).ShouldBe(revisions[0].Text(field), field);
            }

            revisions[0].Text("sentDate").ShouldBe(today.AddDays(-5).Iso());
            revisions[1].Has("sentDate").ShouldBeFalse();

            // Son değişiklik sırasında başa gelir; geçerli tutar değişmediği için özet değişmez.
            (await client.ListQuotesOkAsync(session)).Ids()[0].ShouldBe(sent.Id());
            (await client.SummaryOkAsync(session, customerId))
                .GetRawText()
                .ShouldBe(summaryBefore.GetRawText());

            // R1 gönderilip yeniden revize edilince R2 açılır: boşluksuz.
            var r1Sent = await client.SendRevisionOkAsync(session, revised, today);
            var r2 = await client.OpenRevisionOkAsync(session, r1Sent, today);
            r2.Text("currentRevision").ShouldBe("R1");
            r2.Draft().Text("revision").ShouldBe("R2");
            (await client.RevisionsOkAsync(session, sent.Id()))
                .Select(r => r.Text("revision"))
                .ShouldBe(["R0", "R1", "R2"]);
        }
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("revised")]
    [InlineData("lost")]
    [InlineData("abandoned")]
    [InlineData("revised-lost")]
    public async Task OpenRevision_NotSent_RejectedNothingWritten(string from)
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Açılamaz {token}");
        var today = factory.Today();
        var quote = await QuoteIn(client, owner, customerId, from, $"Açılamaz {token}", today);
        var revisionsBefore = await factory.RevisionRowsAsync(factory.TenantA, quote.Id());
        var eventsBefore = await factory.EventCountAsync(factory.TenantA);

        using var response = await client.TransitionQuoteAsync(
            owner,
            quote.Id(),
            QuoteTransitionRequests.TransitionBody(
                QuoteRevisionRequests.Revised,
                today,
                quote.Version()
            )
        );

        await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, "quote.invalid_transition");
        (await client.GetQuoteOkAsync(owner, quote.Id())).GetRawText().ShouldBe(quote.GetRawText());
        (await factory.RevisionRowsAsync(factory.TenantA, quote.Id()))
            .Snapshot()
            .ShouldBe(revisionsBefore.Snapshot());
        (await factory.EventCountAsync(factory.TenantA)).ShouldBe(eventsBefore);
    }

    /// <summary>Plan A-5: açma tarihi zorunlu; yalnız "bugünden ileri olamaz" denetlenir, saklanmaz.</summary>
    [Fact]
    public async Task OpenRevision_Date_TodayAcceptedTomorrowRejected()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Açma Tarihi {token}");
        var today = factory.Today();
        var sent = await client.SentAsync(
            owner,
            customerId,
            $"Açma Tarihi {token}",
            today.AddDays(-4),
            today.AddDays(-3)
        );
        var eventsBefore = await factory.EventCountAsync(factory.TenantA);

        using (
            var response = await client.TransitionQuoteAsync(
                owner,
                sent.Id(),
                QuoteTransitionRequests.TransitionBody(
                    QuoteRevisionRequests.Revised,
                    today.AddDays(1),
                    sent.Version()
                )
            )
        )
        {
            var problem = await response.ShouldBeProblemAsync(
                HttpStatusCode.BadRequest,
                "request.validation_failed"
            );
            problem
                .FieldErrors()
                .ShouldBe(new[] { ("date", "Revizyon tarihi bugünden ileri olamaz.") });
        }

        (await client.GetQuoteOkAsync(owner, sent.Id())).GetRawText().ShouldBe(sent.GetRawText());
        (await factory.RevisionRowsAsync(factory.TenantA, sent.Id())).Count.ShouldBe(1);
        (await factory.EventCountAsync(factory.TenantA)).ShouldBe(eventsBefore);

        // Bugün kabul edilir; tarih saklanmaz (olay tarihsizdir, gönderim tarihleri değişmez).
        var revised = await client.OpenRevisionOkAsync(owner, sent, today);
        revised.Text("status").ShouldBe("revised");
        revised.Text("sentDate").ShouldBe(today.AddDays(-3).Iso());
        var events = await factory.EventsAsync(factory.TenantA, sent.Id());
        events[^1].Type.ShouldBe(EventLogType.RevisionOpened);
        events[^1].Date.ShouldBeNull();
        (await client.RevisionsOkAsync(owner, sent.Id()))[1].Has("sentDate").ShouldBeFalse();

        // Başka kurala tabi değildir: son gönderimden önceki bir tarih de kabul edilir.
        var other = await client.SentAsync(
            owner,
            customerId,
            $"Açma Tarihi 2 {token}",
            today.AddDays(-2),
            today
        );
        (await client.OpenRevisionOkAsync(owner, other, today.AddDays(-30)))
            .Text("status")
            .ShouldBe("revised");
    }

    [Fact]
    public async Task UpdateRevision_VersionFields_Saved()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var today = factory.Today();

        foreach (var user in new[] { factory.TenantA, factory.TenantASales })
        {
            var session = await client.TokenForAsync(factory, user);
            var customerId = await client.CreateCustomerIdAsync(
                session,
                $"Taslak Düzenle {user.Role} {token}"
            );
            var revised = await client.RevisedAsync(
                session,
                customerId,
                $"Taslak Düzenle {user.Role} {token}",
                today.AddDays(-2),
                today
            );
            var eventsBefore = await factory.EventCountAsync(factory.TenantA);
            var subject = new string('k', 200);

            var saved = await client.UpdateRevisionOkAsync(
                session,
                revised,
                "  " + subject + "  ",
                "999.999.999.999,99",
                today.AddDays(-2),
                $"  Revizyon notu {token}  "
            );

            // Geçerli sürüm değişmez; taslak tutarı ayrı görünür.
            saved.Text("status").ShouldBe("revised");
            saved.Text("amount").ShouldBe("100000.00");
            saved.Text("subject").ShouldBe(revised.Text("subject"));
            saved.Draft().Text("amount").ShouldBe("999999999999.99");
            saved.Version().ShouldNotBe(revised.Version());
            var draft = await client.RevisionOkAsync(session, revised.Id(), 1);
            draft.Text("subject").ShouldBe(subject);
            draft.Text("amount").ShouldBe("999999999999.99");
            draft.Text("validUntil").ShouldBe(today.AddDays(-2).Iso());
            draft.Text("note").ShouldBe($"Revizyon notu {token}");
            draft.Text("state").ShouldBe("draft");

            // Taslağın kaydedilmesi olay değildir.
            (await factory.EventCountAsync(factory.TenantA)).ShouldBe(eventsBefore);

            // 0006 alan kuralları: boş konu, biçimsiz tutar, geçerlilik < teklif tarihi.
            foreach (
                var (body, field, message) in new[]
                {
                    (
                        QuoteRevisionRequests.RevisionBody(saved, " ", "1"),
                        "subject",
                        "Konu zorunludur."
                    ),
                    (
                        QuoteRevisionRequests.RevisionBody(saved, "Konu", "1.2.3"),
                        "amount",
                        "Tutarı 1.250.000,50 biçiminde girin."
                    ),
                    (
                        QuoteRevisionRequests.RevisionBody(
                            saved,
                            "Konu",
                            "1",
                            saved.QuoteDate().AddDays(-1)
                        ),
                        "validUntil",
                        "Geçerlilik tarihi teklif tarihinden önce olamaz."
                    ),
                }
            )
            {
                using var response = await client.UpdateQuoteAsync(session, saved.Id(), body);
                var problem = await response.ShouldBeProblemAsync(
                    HttpStatusCode.BadRequest,
                    "request.validation_failed"
                );
                problem.FieldErrors().ShouldBe(new[] { (field, message) });
            }

            (await client.RevisionOkAsync(session, revised.Id(), 1))
                .GetRawText()
                .ShouldBe(draft.GetRawText());
        }
    }

    [Fact]
    public async Task UpdateRevision_QuoteFields_Rejected()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Teklif Alanı {token}");
        var otherCustomer = await client.CreateCustomerIdAsync(owner, $"Başka Müşteri {token}");
        var today = factory.Today();
        var revised = await client.RevisedAsync(
            owner,
            customerId,
            $"Teklif Alanı {token}",
            today.AddDays(-3),
            today
        );
        var before = await client.RevisionsRawAsync(owner, revised.Id());
        var body = QuoteRevisionRequests.RevisionBody(revised, "Yeni konu", "5,00");

        foreach (
            var (changed, fields) in new[]
            {
                (body.With("customerId", otherCustomer), new[] { "customerId" }),
                (body.With("assigneeId", factory.TenantASales.UserId), new[] { "assigneeId" }),
                (body.With("quoteDate", today.AddDays(-1).Iso()), new[] { "quoteDate" }),
                (
                    body.With("customerId", otherCustomer)
                        .With("assigneeId", factory.TenantASales.UserId)
                        .With("quoteDate", today.AddDays(-1).Iso()),
                    new[] { "customerId", "assigneeId", "quoteDate" }
                ),
            }
        )
        {
            using var response = await client.UpdateQuoteAsync(owner, revised.Id(), changed);
            var problem = await response.ShouldBeProblemAsync(
                HttpStatusCode.BadRequest,
                "request.validation_failed"
            );
            problem
                .FieldErrors()
                .OrderBy(e => e.Field, StringComparer.Ordinal)
                .ShouldBe(
                    fields
                        .Select(f => (f, "Revizyonda değiştirilemez."))
                        .OrderBy(e => e.f, StringComparer.Ordinal)
                );
            (await client.GetQuoteOkAsync(owner, revised.Id()))
                .GetRawText()
                .ShouldBe(revised.GetRawText());
            (await client.RevisionsRawAsync(owner, revised.Id())).ShouldBe(before);
        }

        // Aynı değerler serbesttir.
        (await client.UpdateQuoteOkAsync(owner, revised.Id(), body))
            .Draft()
            .Text("amount")
            .ShouldBe("5.00");
    }

    [Fact]
    public async Task UpdateRevision_PreviousVersionsUnchanged()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Önceki Sürüm {token}");
        var today = factory.Today();
        var revised = await client.RevisedAsync(
            owner,
            customerId,
            $"Önceki Sürüm {token}",
            today.AddDays(-6),
            today
        );
        var r1 = await client.UpdateRevisionOkAsync(owner, revised, $"R1 konu {token}", "110.000");
        var r1Sent = await client.SendRevisionOkAsync(owner, r1, today.AddDays(-2));
        var r2 = await client.OpenRevisionOkAsync(owner, r1Sent, today);
        var rowsBefore = await factory.RevisionRowsAsync(factory.TenantA, revised.Id());
        var sentBefore = rowsBefore.Take(2).Snapshot();
        var listBefore = (await client.RevisionsOkAsync(owner, revised.Id()))
            .Take(2)
            .Select(r => r.GetRawText())
            .ToArray();

        var current = r2;
        for (var i = 1; i <= 3; i++)
        {
            current = await client.UpdateRevisionOkAsync(
                owner,
                current,
                $"R2 konu {i} {token}",
                $"{120 + i}.000",
                null,
                $"R2 not {i}"
            );
        }

        var rowsAfter = await factory.RevisionRowsAsync(factory.TenantA, revised.Id());
        rowsAfter.Count.ShouldBe(3);
        rowsAfter.Take(2).Snapshot().ShouldBe(sentBefore);
        (await client.RevisionsOkAsync(owner, revised.Id()))
            .Take(2)
            .Select(r => r.GetRawText())
            .ShouldBe(listBefore);
        rowsAfter[2].Amount.ShouldBe(123_000m);
        current.Text("amount").ShouldBe("110000.00");

        // Gönderilmiş (REVİZYONDA olmayan) teklif düzenlenemez: sürümleri değişmez.
        var sentAgain = await client.SendRevisionOkAsync(owner, current, today);
        var frozen = (await factory.RevisionRowsAsync(factory.TenantA, revised.Id())).Snapshot();
        using var response = await client.UpdateQuoteAsync(
            owner,
            sentAgain.Id(),
            QuoteRevisionRequests.RevisionBody(sentAgain, "Gönderilmiş", "1")
        );
        await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, "quote.not_editable");
        var rowsFinal = await factory.RevisionRowsAsync(factory.TenantA, revised.Id());
        rowsFinal.Snapshot().ShouldBe(frozen);
        rowsFinal.ShouldAllBe(r => r.SentDate != null);
    }

    [Fact]
    public async Task SendRevision_Revised_SentFrozen()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var today = factory.Today();

        foreach (var user in new[] { factory.TenantA, factory.TenantASales })
        {
            var session = await client.TokenForAsync(factory, user);
            var customerId = await client.CreateCustomerIdAsync(
                session,
                $"Revizyon Gönder {user.Role} {token}"
            );
            var revised = await client.RevisedAsync(
                session,
                customerId,
                $"Revizyon Gönder {user.Role} {token}",
                today.AddDays(-7),
                today
            );
            var edited = await client.UpdateRevisionOkAsync(
                session,
                revised,
                $"Yeni konu {user.Role} {token}",
                "120.000"
            );

            var sent = await client.SendRevisionOkAsync(session, edited, today.AddDays(-1));

            sent.Text("status").ShouldBe("sent");
            sent.Text("currentRevision").ShouldBe("R1");
            sent.Text("revision").ShouldBe("R1");
            sent.Text("amount").ShouldBe("120000.00");
            sent.Text("subject").ShouldBe($"Yeni konu {user.Role} {token}");
            sent.Text("sentDate").ShouldBe(today.AddDays(-1).Iso());
            sent.Has("draftRevision").ShouldBeFalse();
            sent.GetProperty("ageDays").GetInt32().ShouldBe(7);
            var revisions = await client.RevisionsOkAsync(session, revised.Id());
            revisions.Select(r => r.Text("state")).ShouldBe(["sent", "sent"]);
            revisions[1].Text("sentDate").ShouldBe(today.AddDays(-1).Iso());

            // Değişmez: geçerli sürüm = en yüksek gönderim tarihli sürüm.
            var currentNo = -1;
            await factory.WithTenantDbAsync(user, async db =>
                currentNo = await db
                    .Quotes.AsNoTracking()
                    .Where(q => q.Id == revised.Id())
                    .Select(q => q.CurrentRevisionNo)
                    .SingleAsync()
            );
            var rows = await factory.RevisionRowsAsync(user, revised.Id());
            currentNo.ShouldBe(rows.Where(r => r.SentDate != null).Max(r => r.RevisionNo));

            // Gönderilen sürüm donar: düzenleme reddedilir.
            using var response = await client.UpdateQuoteAsync(
                session,
                sent.Id(),
                QuoteRevisionRequests.RevisionBody(sent, "Donmuş", "1")
            );
            await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, "quote.not_editable");
            (await client.RevisionsOkAsync(session, revised.Id()))[1]
                .GetRawText()
                .ShouldBe(revisions[1].GetRawText());
        }
    }

    [Fact]
    public async Task SendRevision_DateRules_RejectedAndAccepted()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Gönderim Tarihi {token}");
        var today = factory.Today();
        var revised = await client.RevisedAsync(
            owner,
            customerId,
            $"Gönderim Tarihi {token}",
            today.AddDays(-3),
            today
        );
        var rowsBefore = await factory.RevisionRowsAsync(factory.TenantA, revised.Id());
        var eventsBefore = await factory.EventCountAsync(factory.TenantA);

        foreach (
            var (date, message) in new[]
            {
                (today.AddDays(1), "Gönderim tarihi bugünden ileri olamaz."),
                (
                    today.AddDays(-4),
                    "Gönderim tarihi önceki sürümün gönderim tarihinden önce olamaz."
                ),
            }
        )
        {
            using var response = await client.TransitionQuoteAsync(
                owner,
                revised.Id(),
                QuoteTransitionRequests.TransitionBody("sent", date, revised.Version())
            );
            var problem = await response.ShouldBeProblemAsync(
                HttpStatusCode.BadRequest,
                "request.validation_failed"
            );
            problem.FieldErrors().ShouldBe(new[] { ("date", message) });
            (await client.GetQuoteOkAsync(owner, revised.Id()))
                .GetRawText()
                .ShouldBe(revised.GetRawText());
        }

        (await factory.RevisionRowsAsync(factory.TenantA, revised.Id()))
            .Snapshot()
            .ShouldBe(rowsBefore.Snapshot());
        (await factory.EventCountAsync(factory.TenantA)).ShouldBe(eventsBefore);

        // Sınır: önceki sürümün gönderim günü kabul edilir.
        var r1 = await client.SendRevisionOkAsync(owner, revised, today.AddDays(-3));
        r1.Text("sentDate").ShouldBe(today.AddDays(-3).Iso());

        // R2'nin alt sınırı R1'in gönderim tarihidir; bugün sınırdır.
        var r1Later = await client.SentAsync(
            owner,
            customerId,
            $"Gönderim Tarihi 2 {token}",
            today.AddDays(-5),
            today.AddDays(-5)
        );
        var r1Revised = await client.OpenRevisionOkAsync(owner, r1Later, today);
        var r1SentLater = await client.SendRevisionOkAsync(owner, r1Revised, today.AddDays(-1));
        var r2 = await client.OpenRevisionOkAsync(owner, r1SentLater, today);
        using (
            var response = await client.TransitionQuoteAsync(
                owner,
                r2.Id(),
                QuoteTransitionRequests.TransitionBody("sent", today.AddDays(-2), r2.Version())
            )
        )
        {
            await response.ShouldBeProblemAsync(
                HttpStatusCode.BadRequest,
                "request.validation_failed"
            );
        }

        (await client.SendRevisionOkAsync(owner, r2, today)).Text("sentDate").ShouldBe(today.Iso());
    }

    [Theory]
    [InlineData("lost")]
    [InlineData("abandoned")]
    public async Task CloseRevised_LostAndAbandoned_DraftUnsent(string target)
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var sales = await client.TokenForAsync(factory, factory.TenantASales);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Revize Kapat {token}");
        var today = factory.Today();
        var revised = await client.RevisedAsync(
            owner,
            customerId,
            $"Revize Kapat {token}",
            today.AddDays(-5),
            today
        );
        var r1Sent = await client.SendRevisionOkAsync(owner, revised, today.AddDays(-2));
        var r2 = await client.OpenRevisionOkAsync(owner, r1Sent, today);
        r2 = await client.UpdateRevisionOkAsync(owner, r2, $"R2 {token}", "150.000");
        var reason = target == "lost" ? "price" : null;

        // Kapanış tarihinin alt sınırı son gönderim (R1) tarihidir.
        using (
            var response = await client.TransitionQuoteAsync(
                sales,
                r2.Id(),
                QuoteTransitionRequests.TransitionBody(
                    target,
                    today.AddDays(-3),
                    r2.Version(),
                    reason
                )
            )
        )
        {
            var problem = await response.ShouldBeProblemAsync(
                HttpStatusCode.BadRequest,
                "request.validation_failed"
            );
            problem
                .FieldErrors()
                .ShouldBe(new[] { ("date", "Kapanış tarihi gönderim tarihinden önce olamaz.") });
        }

        var closed = await client.TransitionOkAsync(
            sales,
            r2,
            target,
            today.AddDays(-2),
            reason,
            "Kapanış notu"
        );

        closed.Text("status").ShouldBe(target);
        closed.Text("closedDate").ShouldBe(today.AddDays(-2).Iso());
        closed.Text("currentRevision").ShouldBe("R1");
        closed.Has("draftRevision").ShouldBeFalse();
        closed.Has("ageDays").ShouldBeFalse();
        var revisions = await client.RevisionsOkAsync(owner, r2.Id());
        revisions.Select(r => r.Text("revision")).ShouldBe(["R0", "R1", "R2"]);
        revisions.Select(r => r.Text("state")).ShouldBe(["sent", "sent", "unsent"]);
        revisions[2].Text("amount").ShouldBe("150000.00");
        revisions[2].Has("sentDate").ShouldBeFalse();
        var events = await factory.EventsAsync(factory.TenantA, r2.Id());
        events[^1].Type.ShouldBe(target == "lost" ? EventLogType.Lost : EventLogType.Abandoned);
        events[^1].FromStatus.ShouldBe(QuoteStatus.Revised);

        // Gönderilmemiş sürüm salt okunurdur.
        using var edit = await client.UpdateQuoteAsync(
            owner,
            closed.Id(),
            QuoteRevisionRequests.RevisionBody(closed, "Kapalı", "1")
        );
        await edit.ShouldBeProblemAsync(HttpStatusCode.Conflict, "quote.not_editable");
    }

    [Theory]
    [InlineData("revised", "revised")]
    [InlineData("draft", "revised")]
    [InlineData("lost", "revised")]
    [InlineData("abandoned", "revised")]
    [InlineData("revised-lost", "revised")]
    [InlineData("revised-lost", "sent")]
    [InlineData("revised-abandoned", "sent")]
    [InlineData("revised-abandoned", "revised")]
    [InlineData("revised", "draft")]
    [InlineData("revised", "won")]
    [InlineData("revised", "Revised")]
    public async Task RevisionTransition_Invalid_RejectedNothingWritten(string from, string target)
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Geçersiz R {token}");
        var today = factory.Today();
        var quote = await QuoteIn(client, owner, customerId, from, $"Geçersiz R {token}", today);
        var rowsBefore = await factory.RevisionRowsAsync(factory.TenantA, quote.Id());
        var eventsBefore = await factory.EventCountAsync(factory.TenantA);

        using var response = await client.TransitionQuoteAsync(
            owner,
            quote.Id(),
            QuoteTransitionRequests.TransitionBody(target, today, quote.Version(), "price")
        );

        var problem = await response.ShouldBeProblemAsync(
            HttpStatusCode.Conflict,
            "quote.invalid_transition"
        );
        problem.Text("title").ShouldBe("Bu teklifin durumu bu şekilde değiştirilemez.");
        (await client.GetQuoteOkAsync(owner, quote.Id())).GetRawText().ShouldBe(quote.GetRawText());
        (await factory.RevisionRowsAsync(factory.TenantA, quote.Id()))
            .Snapshot()
            .ShouldBe(rowsBefore.Snapshot());
        (await factory.EventCountAsync(factory.TenantA)).ShouldBe(eventsBefore);
    }

    [Fact]
    public async Task Revision_Concurrent_OneAppliedNoGap()
    {
        var token = CustomerRequests.NewToken();
        using var setup = factory.CreateClient();
        var owner = await setup.TokenForAsync(factory, factory.TenantA);
        var sales = await setup.TokenForAsync(factory, factory.TenantASales);
        var customerId = await setup.CreateCustomerIdAsync(owner, $"Revizyon Yarışı {token}");
        var today = factory.Today();

        for (var round = 0; round < 9; round++)
        {
            var kind = round % 3; // 0: revize + revize, 1: revize + kapanış, 2: düzenleme + gönderim
            var start =
                kind == 2
                    ? await setup.RevisedAsync(
                        owner,
                        customerId,
                        $"Yarış {round} {token}",
                        today.AddDays(-1),
                        today
                    )
                    : await setup.SentAsync(
                        owner,
                        customerId,
                        $"Yarış {round} {token}",
                        today.AddDays(-1),
                        today.AddDays(-1)
                    );
            var eventsBefore = (await factory.EventsAsync(factory.TenantA, start.Id())).Count;
            using var first = factory.CreateClient();
            using var second = factory.CreateClient();

            var firstTask =
                kind == 2
                    ? first.UpdateQuoteAsync(
                        owner,
                        start.Id(),
                        QuoteRevisionRequests.RevisionBody(start, "Yarış konusu", "7,77")
                    )
                    : first.TransitionQuoteAsync(
                        owner,
                        start.Id(),
                        QuoteTransitionRequests.TransitionBody(
                            QuoteRevisionRequests.Revised,
                            today,
                            start.Version()
                        )
                    );
            var secondTask = kind switch
            {
                0 => second.TransitionQuoteAsync(
                    sales,
                    start.Id(),
                    QuoteTransitionRequests.TransitionBody(
                        QuoteRevisionRequests.Revised,
                        today,
                        start.Version()
                    )
                ),
                1 => second.TransitionQuoteAsync(
                    sales,
                    start.Id(),
                    QuoteTransitionRequests.TransitionBody("abandoned", today, start.Version())
                ),
                _ => second.TransitionQuoteAsync(
                    sales,
                    start.Id(),
                    QuoteTransitionRequests.TransitionBody("sent", today, start.Version())
                ),
            };
            var responses = await Task.WhenAll(firstTask, secondTask);

            responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
            var loser = responses.Single(r => r.StatusCode != HttpStatusCode.OK);
            await loser.ShouldBeProblemAsync(HttpStatusCode.Conflict, "quote.concurrency_conflict");
            var winner = await responses
                .Single(r => r.StatusCode == HttpStatusCode.OK)
                .ReadElementAsync();
            foreach (var response in responses)
            {
                response.Dispose();
            }

            var stored = await setup.GetQuoteOkAsync(owner, start.Id());
            stored.GetRawText().ShouldBe(winner.GetRawText());
            var rows = await factory.RevisionRowsAsync(factory.TenantA, start.Id());
            rows.Select(r => r.RevisionNo).ShouldBe(Enumerable.Range(0, rows.Count));
            var events = await factory.EventsAsync(factory.TenantA, start.Id());
            switch (kind)
            {
                case 0:
                    rows.Count.ShouldBe(2);
                    events.Count.ShouldBe(eventsBefore + 1);
                    events[^1].Type.ShouldBe(EventLogType.RevisionOpened);
                    events[^1].RevisionNo.ShouldBe(1);
                    break;
                case 1:
                    events.Count.ShouldBe(eventsBefore + 1);
                    if (stored.Text("status") == "revised")
                    {
                        rows.Count.ShouldBe(2);
                        events[^1].Type.ShouldBe(EventLogType.RevisionOpened);
                    }
                    else
                    {
                        stored.Text("status").ShouldBe("abandoned");
                        rows.Count.ShouldBe(1);
                        events[^1].Type.ShouldBe(EventLogType.Abandoned);
                    }

                    break;
                default:
                    rows.Count.ShouldBe(2);
                    if (stored.Text("status") == "sent")
                    {
                        events.Count.ShouldBe(eventsBefore + 1);
                        events[^1].Type.ShouldBe(EventLogType.RevisionSent);
                        rows[1].Amount.ShouldBe(100_000m);
                        rows[1].SentDate.ShouldBe(today);
                    }
                    else
                    {
                        events.Count.ShouldBe(eventsBefore);
                        stored.Draft().Text("amount").ShouldBe("7.77");
                        rows[1].SentDate.ShouldBeNull();
                    }

                    break;
            }
        }
    }

    /// <summary>İstenen durumda teklif: draft · sent · revised · lost · abandoned · revised-lost · revised-abandoned.</summary>
    private static async Task<JsonElement> QuoteIn(
        HttpClient client,
        string token,
        Guid customerId,
        string from,
        string subject,
        DateOnly today
    )
    {
        var quoteDate = today.AddDays(-3);
        switch (from)
        {
            case "draft":
                return await client.DraftAsync(token, customerId, subject, quoteDate);
            case "sent":
                return await client.SentAsync(token, customerId, subject, quoteDate, quoteDate);
            case "revised":
                return await client.RevisedAsync(token, customerId, subject, quoteDate, today);
            case "lost":
                return await client.TransitionOkAsync(
                    token,
                    await client.SentAsync(token, customerId, subject, quoteDate, quoteDate),
                    "lost",
                    today,
                    "price"
                );
            case "abandoned":
                return await client.TransitionOkAsync(
                    token,
                    await client.DraftAsync(token, customerId, subject, quoteDate),
                    "abandoned",
                    today
                );
            case "revised-lost":
                return await client.TransitionOkAsync(
                    token,
                    await client.RevisedAsync(token, customerId, subject, quoteDate, today),
                    "lost",
                    today,
                    "timing"
                );
            case "revised-abandoned":
                return await client.TransitionOkAsync(
                    token,
                    await client.RevisedAsync(token, customerId, subject, quoteDate, today),
                    "abandoned",
                    today
                );
            default:
                throw new ArgumentOutOfRangeException(nameof(from));
        }
    }
}
