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
/// Spec 0008 — AC-6 (gönderilmiş sürümü güncelleme ve her sürümü silme girişimi koruyucuda ve
/// tetikleyicide reddedilir, satır değişmez) ve AC-10 (revizyon açma ve gönderme birer olay satırı;
/// olay yazılamazsa revizyon da yazılmaz; Geçmiş sürüm etiketiyle).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuoteRevisionEventLogTests(ApiFactory factory)
{
    [Fact]
    public async Task SentRevision_UpdateOrDelete_Rejected()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Sürüm Salt Ekleme {token}");
        var today = factory.Today();
        var revised = await client.RevisedAsync(
            owner,
            customerId,
            $"Sürüm Salt Ekleme {token}",
            today.AddDays(-2),
            today
        );
        var before = await factory.RevisionRowsAsync(factory.TenantA, revised.Id());
        before.Count.ShouldBe(2);
        before[0].SentDate.ShouldNotBeNull();
        before[1].SentDate.ShouldBeNull();

        // Katman b: DbContext üzerinden gönderilmiş sürümü değiştirme ve her sürümü silme reddedilir.
        foreach (
            var change in new[]
            {
                "modify-sent",
                "sent-date-cleared",
                "remove-sent",
                "remove-draft",
            }
        )
        {
            await factory.WithTenantDbAsync(factory.TenantA, async db =>
            {
                var rows = await db
                    .QuoteRevisions.Where(r => r.QuoteId == revised.Id())
                    .OrderBy(r => r.RevisionNo)
                    .ToListAsync();
                switch (change)
                {
                    case "modify-sent":
                        db.Entry(rows[0]).Property(r => r.Amount).CurrentValue = 1m;
                        break;
                    case "sent-date-cleared":
                        db.Entry(rows[0]).Property(r => r.SentDate).CurrentValue = null;
                        break;
                    case "remove-sent":
                        db.QuoteRevisions.Remove(rows[0]);
                        break;
                    default:
                        db.QuoteRevisions.Remove(rows[1]);
                        break;
                }

                var error = await Should.ThrowAsync<InvalidOperationException>(() =>
                    db.SaveChangesAsync()
                );
                error.Message.ShouldBe(AppendOnlyGuard.RevisionMessage);
            });
        }

        // Katman c: EF'in toplu komutları koruyucuyu atlar; tetikleyici reddeder.
        await factory.WithTenantDbAsync(factory.TenantA, async db =>
        {
            var all = db.QuoteRevisions.Where(r => r.QuoteId == revised.Id());
            var sent = all.Where(r => r.SentDate != null);
            var update = await Should.ThrowAsync<PostgresException>(() =>
                sent.ExecuteUpdateAsync(s => s.SetProperty(r => r.Amount, 1m))
            );
            update.SqlState.ShouldBe("P0001");
            update.MessageText.ShouldContain("append-only");
            var clear = await Should.ThrowAsync<PostgresException>(() =>
                sent.ExecuteUpdateAsync(s => s.SetProperty(r => r.SentDate, (DateOnly?)null))
            );
            clear.SqlState.ShouldBe("P0001");
            foreach (var rows in new[] { sent, all.Where(r => r.SentDate == null) })
            {
                var delete = await Should.ThrowAsync<PostgresException>(() =>
                    rows.ExecuteDeleteAsync()
                );
                delete.SqlState.ShouldBe("P0001");
            }

            var truncate = await Should.ThrowAsync<PostgresException>(() =>
                db.Database.ExecuteSqlRawAsync("TRUNCATE quote_revisions")
            );
            truncate.SqlState.ShouldBe("P0001");
        });

        (await factory.RevisionRowsAsync(factory.TenantA, revised.Id()))
            .Snapshot()
            .ShouldBe(before.Snapshot());

        // Taslak sürüm uygulama yoluyla düzenlenip gönderilebilir (gönderilmemiş satırın UPDATE'i serbest).
        var edited = await client.UpdateRevisionOkAsync(owner, revised, "Düzenlendi", "2");
        (await client.SendRevisionOkAsync(owner, edited, today)).Text("amount").ShouldBe("2.00");
    }

    [Fact]
    public async Task RevisionEvents_OpenAndSend_OneRowEach()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var sales = await client.TokenForAsync(factory, factory.TenantASales);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Revizyon Olay {token}");
        var today = factory.Today();
        var note = $"Zebercet revizyon notu {token}";
        var sent = await client.SentAsync(
            owner,
            customerId,
            $"Revizyon Olay {token}",
            today.AddDays(-6),
            today.AddDays(-6)
        );

        factory.Clock.Advance(TimeSpan.FromSeconds(20));
        var openedAt = factory.Clock.GetUtcNow();
        var r1 = await client.OpenRevisionOkAsync(sales, sent, today);
        factory.Clock.Advance(TimeSpan.FromSeconds(20));
        r1 = await client.UpdateRevisionOkAsync(sales, r1, $"Gizli konu {token}", "5", null, note);
        r1 = await client.UpdateRevisionOkAsync(sales, r1, $"Gizli konu {token}", "6", null, note);
        factory.Clock.Advance(TimeSpan.FromSeconds(20));
        var sentAt = factory.Clock.GetUtcNow();
        var r1Sent = await client.SendRevisionOkAsync(owner, r1, today.AddDays(-1));
        var r2 = await client.OpenRevisionOkAsync(owner, r1Sent, today);

        var events = await factory.EventsAsync(factory.TenantA, sent.Id());
        events
            .Select(e => e.Type)
            .ShouldBe([
                EventLogType.Created,
                EventLogType.Sent,
                EventLogType.RevisionOpened,
                EventLogType.RevisionSent,
                EventLogType.RevisionOpened,
            ]);
        var opened = events[2];
        (opened.FromStatus, opened.ToStatus).ShouldBe(
            ((QuoteStatus?)QuoteStatus.Sent, QuoteStatus.Revised)
        );
        opened.RevisionNo.ShouldBe(1);
        opened.Date.ShouldBeNull();
        opened.UserId.ShouldBe(factory.TenantASales.UserId);
        opened.OccurredAt.ShouldBe(openedAt);
        var revisionSent = events[3];
        (revisionSent.FromStatus, revisionSent.ToStatus).ShouldBe(
            ((QuoteStatus?)QuoteStatus.Revised, QuoteStatus.Sent)
        );
        revisionSent.RevisionNo.ShouldBe(1);
        revisionSent.Date.ShouldBe(today.AddDays(-1));
        revisionSent.UserId.ShouldBe(factory.TenantA.UserId);
        revisionSent.OccurredAt.ShouldBe(sentAt);
        events[4].RevisionNo.ShouldBe(2);
        events[0].RevisionNo.ShouldBeNull();
        events[1].RevisionNo.ShouldBeNull();
        r2.Draft().Text("revision").ShouldBe("R2");

        // Geçmiş: "R1 açıldı", "R1 gönderildi · tarih", "R2 açıldı"; konu ve not yok.
        using var response = await client.GetHistoryAsync(owner, sent.Id());
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldNotContain("Zebercet");
        body.ShouldNotContain("Gizli konu");
        var history = (await response.ReadElementAsync()).EnumerateArray().ToArray();
        history
            .Select(e => e.Text("type"))
            .ShouldBe(["created", "sent", "revision_opened", "revision_sent", "revision_opened"]);
        history[0].Has("revision").ShouldBeFalse();
        history[1].Has("revision").ShouldBeFalse();
        history[2].Text("revision").ShouldBe("R1");
        history[2].Text("fromStatus").ShouldBe("sent");
        history[2].Text("toStatus").ShouldBe("revised");
        history[2].Has("date").ShouldBeFalse();
        history[2].Text("userName").ShouldBe(factory.TenantASales.UserName);
        history[3].Text("revision").ShouldBe("R1");
        history[3].Text("fromStatus").ShouldBe("revised");
        history[3].Text("toStatus").ShouldBe("sent");
        history[3].Text("date").ShouldBe(today.AddDays(-1).Iso());
        history[4].Text("revision").ShouldBe("R2");
    }

    [Theory]
    [InlineData("append-throws")]
    [InlineData("insert-rejected")]
    public async Task OpenRevision_EventAppendFails_NothingWritten(string failure)
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var owner = await client.TokenForAsync(factory, factory.TenantA);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Atomik Revizyon {token}");
        var today = factory.Today();
        var sent = await client.SentAsync(
            owner,
            customerId,
            $"Atomik R {token}",
            today.AddDays(-1),
            today.AddDays(-1)
        );
        var revised = await client.RevisedAsync(
            owner,
            customerId,
            $"Atomik R2 {token}",
            today.AddDays(-1),
            today
        );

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
            var (quote, target) in new[]
            {
                (sent, QuoteRevisionRequests.Revised),
                (revised, "sent"),
                (revised, "abandoned"),
            }
        )
        {
            var rowsBefore = await factory.RevisionRowsAsync(factory.TenantA, quote.Id());
            var eventsBefore = (await factory.EventsAsync(factory.TenantA, quote.Id())).Count;
            using var response = await failingClient.TransitionQuoteAsync(
                owner,
                quote.Id(),
                QuoteTransitionRequests.TransitionBody(target, today, quote.Version())
            );
            await response.ShouldBeProblemAsync(HttpStatusCode.InternalServerError, "server.error");
            (await client.GetQuoteOkAsync(owner, quote.Id()))
                .GetRawText()
                .ShouldBe(quote.GetRawText());
            (await factory.RevisionRowsAsync(factory.TenantA, quote.Id()))
                .Snapshot()
                .ShouldBe(rowsBefore.Snapshot());
            (await factory.EventsAsync(factory.TenantA, quote.Id())).Count.ShouldBe(eventsBefore);
        }

        // Olay yazılabildiğinde aynı revizyon açılır.
        (await client.OpenRevisionOkAsync(owner, sent, today)).Text("status").ShouldBe("revised");
    }

    /// <summary>
    /// Test-yalnız <see cref="IEventLog"/> dekoratörü (0007 deseni): <c>append-throws</c> eklemede düşer;
    /// <c>insert-rejected</c> satırı var olmayan bir kullanıcıyla ekler — veritabanı reddeder, böylece
    /// revizyonla aynı transaction'ın geri alındığı da sınanır.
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
