using System.Net;
using System.Reflection;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Persistence.Interceptors;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0007 — AC-6 (oluşturma ve her geçiş tam bir olay satırı; olay yazılamazsa geçiş yok; olay satırı
/// güncellenemez/silinemez: koruyucu ve tetikleyici) ve AC-7 (Geçmiş eskiden yeniye, açıklamasız).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuoteEventLogTests(ApiFactory factory)
{
    [Fact]
    public async Task QuoteEvents_CreateAndTransitions_OneRowEach()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var sales = await client.TokenForAsync(factory, factory.TenantASales);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Olay Müşteri {token}");
        var today = factory.Today();

        var createdAt = factory.Clock.GetUtcNow();
        var draft = await client.DraftAsync(owner, customerId, $"Olay {token}", today.AddDays(-4));
        factory.Clock.Advance(TimeSpan.FromSeconds(30));
        var sentAt = factory.Clock.GetUtcNow();
        var sent = await client.TransitionOkAsync(sales, draft, "sent", today.AddDays(-2));
        factory.Clock.Advance(TimeSpan.FromSeconds(30));
        var lostAt = factory.Clock.GetUtcNow();
        _ = await client.TransitionOkAsync(
            owner,
            sent,
            "lost",
            today.AddDays(-1),
            "competitor",
            $"Rakip notu {token}"
        );

        var events = await factory.EventsAsync(factory.TenantA, draft.Id());
        events.Count.ShouldBe(3);
        events.ShouldAllBe(e =>
            e.OrganizationId == factory.TenantA.OrganizationId
            && e.EntityType == "quote"
            && e.EntityId == draft.Id()
        );
        events.Select(e => e.Id).Distinct().Count().ShouldBe(3);
        Check(events[0], EventLogType.Created, null, QuoteStatus.Draft, null, null);
        events[0].UserId.ShouldBe(factory.TenantA.UserId);
        events[0].OccurredAt.ShouldBe(createdAt);
        Check(
            events[1],
            EventLogType.Sent,
            QuoteStatus.Draft,
            QuoteStatus.Sent,
            today.AddDays(-2),
            null
        );
        events[1].UserId.ShouldBe(factory.TenantASales.UserId);
        events[1].OccurredAt.ShouldBe(sentAt);
        Check(
            events[2],
            EventLogType.Lost,
            QuoteStatus.Sent,
            QuoteStatus.Lost,
            today.AddDays(-1),
            LossReason.Competitor
        );
        events[2].UserId.ShouldBe(factory.TenantA.UserId);
        events[2].OccurredAt.ShouldBe(lostAt);

        // TASLAK → VAZGEÇİLDİ: iki satır; düzenleme olay yazmaz.
        var other = await client.DraftAsync(owner, customerId, $"Olay V {token}", today);
        var edited = await client.UpdateQuoteOkAsync(
            owner,
            other.Id(),
            QuoteRequests.UpdateBodyFrom(other).With("amount", "5,00")
        );
        (await factory.EventsAsync(factory.TenantA, other.Id())).Count.ShouldBe(1);
        _ = await client.TransitionOkAsync(sales, edited, "abandoned", today);
        var abandonEvents = await factory.EventsAsync(factory.TenantA, other.Id());
        abandonEvents.Count.ShouldBe(2);
        Check(
            abandonEvents[1],
            EventLogType.Abandoned,
            QuoteStatus.Draft,
            QuoteStatus.Abandoned,
            today,
            null
        );
        abandonEvents[1].UserId.ShouldBe(factory.TenantASales.UserId);
    }

    [Theory]
    [InlineData("append-throws")]
    [InlineData("insert-rejected")]
    public async Task TransitionQuote_EventAppendFails_StatusUnchanged(string failure)
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Atomik Müşteri {token}");
        var today = factory.Today();
        var draft = await client.DraftAsync(owner, customerId, $"Atomik {token}", today);
        var sent = await client.SentAsync(owner, customerId, $"Atomik G {token}", today, today);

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

        foreach (
            var (quote, body) in new[]
            {
                (draft, QuoteTransitionRequests.TransitionBody("sent", today, draft.Version())),
                (
                    draft,
                    QuoteTransitionRequests.TransitionBody("abandoned", today, draft.Version())
                ),
                (
                    sent,
                    QuoteTransitionRequests.TransitionBody("lost", today, sent.Version(), "price")
                ),
            }
        )
        {
            using var response = await failingClient.TransitionQuoteAsync(owner, quote.Id(), body);
            await response.ShouldBeProblemAsync(HttpStatusCode.InternalServerError, "server.error");
            (await client.GetQuoteOkAsync(owner, quote.Id()))
                .GetRawText()
                .ShouldBe(quote.GetRawText());
        }

        (await factory.EventsAsync(factory.TenantA, draft.Id())).Count.ShouldBe(1);
        (await factory.EventsAsync(factory.TenantA, sent.Id())).Count.ShouldBe(2);

        // Olay yazılabildiğinde aynı geçiş uygulanır.
        (await client.TransitionOkAsync(owner, draft, "sent", today))
            .Text("status")
            .ShouldBe("sent");
    }

    [Fact]
    public async Task EventLog_UpdateOrDelete_Rejected()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Salt Ekleme {token}");
        var today = factory.Today();
        var sent = await client.SentAsync(owner, customerId, $"Salt {token}", today, today);
        var before = await factory.EventsAsync(factory.TenantA, sent.Id());
        before.Count.ShouldBe(2);

        // Katman b: DbContext üzerinden değiştirme ve silme kayıtta reddedilir.
        foreach (var change in new[] { "modify", "remove" })
        {
            await factory.WithTenantDbAsync(factory.TenantA, async db =>
            {
                var entry = await db.EventLog.SingleAsync(e =>
                    e.EntityId == sent.Id() && e.Type == EventLogType.Sent
                );
                if (change == "modify")
                {
                    db.Entry(entry).Property(e => e.Date).CurrentValue = today.AddDays(-30);
                }
                else
                {
                    db.EventLog.Remove(entry);
                }

                var error = await Should.ThrowAsync<InvalidOperationException>(() =>
                    db.SaveChangesAsync()
                );
                error.Message.ShouldBe(AppendOnlyGuard.Message);
            });
        }

        // Katman c: EF'in toplu komutları koruyucuyu atlar; tetikleyici reddeder.
        await factory.WithTenantDbAsync(factory.TenantA, async db =>
        {
            var rows = db.EventLog.Where(e => e.EntityId == sent.Id());
            var update = await Should.ThrowAsync<PostgresException>(() =>
                rows.ExecuteUpdateAsync(s => s.SetProperty(e => e.LossReason, LossReason.Other))
            );
            update.SqlState.ShouldBe("P0001");
            update.MessageText.ShouldContain("append-only");
            var delete = await Should.ThrowAsync<PostgresException>(() =>
                rows.ExecuteDeleteAsync()
            );
            delete.SqlState.ShouldBe("P0001");
            var truncate = await Should.ThrowAsync<PostgresException>(() =>
                db.Database.ExecuteSqlRawAsync("TRUNCATE event_log")
            );
            truncate.SqlState.ShouldBe("P0001");
        });

        var after = await factory.EventsAsync(factory.TenantA, sent.Id());
        after.Count.ShouldBe(before.Count);
        for (var i = 0; i < before.Count; i++)
        {
            (
                after[i].Id,
                after[i].Type,
                after[i].Date,
                after[i].LossReason,
                after[i].UserId
            ).ShouldBe(
                (
                    before[i].Id,
                    before[i].Type,
                    before[i].Date,
                    before[i].LossReason,
                    before[i].UserId
                )
            );
        }

        (await client.HistoryOkAsync(owner, sent.Id())).Length.ShouldBe(2);
    }

    [Fact]
    public async Task QuoteHistory_OldestFirst_NoNoteText()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var sales = await client.TokenForAsync(factory, factory.TenantASales);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Geçmiş Müşteri {token}");
        var today = factory.Today();
        var note = $"Zebercet gizli kayıp açıklaması {token}";

        var draft = await client.DraftAsync(
            owner,
            customerId,
            $"Geçmiş {token}",
            today.AddDays(-9)
        );
        factory.Clock.Advance(TimeSpan.FromSeconds(5));
        var sent = await client.TransitionOkAsync(sales, draft, "sent", today.AddDays(-7));
        factory.Clock.Advance(TimeSpan.FromSeconds(5));
        _ = await client.TransitionOkAsync(sales, sent, "lost", today, "other", note);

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
            using var response = await client.GetHistoryAsync(session, draft.Id());
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            var body = await response.Content.ReadAsStringAsync();
            body.ShouldNotContain("Zebercet");
            body.ShouldNotContain(token);
            body.ShouldNotContain("note", Case.Insensitive);
            var events = (await response.ReadElementAsync()).EnumerateArray().ToArray();
            events.Select(e => e.Text("type")).ShouldBe(["created", "sent", "lost"]);
            events
                .Select(e => e.GetProperty("occurredAt").GetDateTimeOffset())
                .ShouldBeInOrder(SortDirection.Ascending);
            events[0].Has("fromStatus").ShouldBeFalse();
            events[0].Text("toStatus").ShouldBe("draft");
            events[0].Has("date").ShouldBeFalse();
            events[0].Text("userName").ShouldBe(factory.TenantA.UserName);
            events[1].Text("fromStatus").ShouldBe("draft");
            events[1].Text("toStatus").ShouldBe("sent");
            events[1].Text("date").ShouldBe(today.AddDays(-7).Iso());
            events[1].Has("lossReason").ShouldBeFalse();
            events[1].Text("userName").ShouldBe(factory.TenantASales.UserName);
            events[2].Text("fromStatus").ShouldBe("sent");
            events[2].Text("toStatus").ShouldBe("lost");
            events[2].Text("date").ShouldBe(today.Iso());
            events[2].Text("lossReason").ShouldBe("other");
            events[2].Text("userName").ShouldBe(factory.TenantASales.UserName);
            body.ShouldNotContain("@");
        }

        // Açıklama teklifin kapanış bilgisinde görünür (panel), Geçmiş'te değil.
        (await client.GetQuoteOkAsync(owner, draft.Id())).Text("closingNote").ShouldBe(note);

        // Saat donukken (aynı an) de ekleme sırası korunur.
        var frozen = await client.DraftAsync(owner, customerId, $"Donuk saat {token}", today);
        var frozenSent = await client.TransitionOkAsync(owner, frozen, "sent", today);
        _ = await client.TransitionOkAsync(owner, frozenSent, "abandoned", today);
        (await client.HistoryOkAsync(owner, frozen.Id()))
            .Select(e => e.Text("type"))
            .ShouldBe(["created", "sent", "abandoned"]);
    }

    private static void Check(
        EventLogEntry entry,
        EventLogType type,
        QuoteStatus? from,
        QuoteStatus to,
        DateOnly? date,
        LossReason? reason
    )
    {
        entry.Type.ShouldBe(type);
        entry.FromStatus.ShouldBe(from);
        entry.ToStatus.ShouldBe(to);
        entry.Date.ShouldBe(date);
        entry.LossReason.ShouldBe(reason);
    }

    /// <summary>
    /// Test-yalnız <see cref="IEventLog"/> dekoratörü (plan R2): <c>append-throws</c> eklemede düşer;
    /// <c>insert-rejected</c> satırı var olmayan bir kullanıcıyla ekler — veritabanı (yabancı anahtar)
    /// reddeder, böylece geçişle aynı transaction'ın geri alındığı da sınanır.
    /// </summary>
    private sealed class FailingEventLog(IEventLog inner, string failure) : IEventLog
    {
        public void Append(EventLogEntry entry)
        {
            if (failure == "append-throws")
            {
                throw new InvalidOperationException("Test: olay kaydı yazılamadı.");
            }

            typeof(EventLogEntry)
                .GetProperty(
                    nameof(EventLogEntry.UserId),
                    BindingFlags.Public | BindingFlags.Instance
                )!
                .SetValue(entry, Guid.CreateVersion7());
            inner.Append(entry);
        }

        public Task<IReadOnlyList<EventLogView>> ListForEntityAsync(
            string entityType,
            Guid entityId,
            CancellationToken cancellationToken
        ) => inner.ListForEntityAsync(entityType, entityId, cancellationToken);
    }
}
