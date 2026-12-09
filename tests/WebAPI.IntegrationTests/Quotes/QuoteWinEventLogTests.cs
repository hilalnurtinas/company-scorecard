using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.Persistence.Interceptors;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0011 — AC-10: "Kazanıldı" olayı ek bilgisiyle (kazanma tarihi, iş no, şablon, taksit sayısı)
/// yazılır ve Geçmiş'te döner; AddJobs migration'ından sonra olay kaydı hâlâ salt eklemedir (plan R8):
/// koruyucu ve tetikleyici yeni sütunlarda da değişikliği ve silmeyi reddeder; önceki satırlarda yeni
/// sütunlar boştur.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class QuoteWinEventLogTests(ApiFactory factory)
{
    [Fact]
    public async Task WinQuote_EventRow_WithJobDetails()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Kazanma Olayı {token}", UserRole.Owner);
        var owner = await client.TokenForAsync(factory, tenant);
        var sales = await factory.AddUserAsync(tenant, $"Satış Olay {token}", UserRole.Sales);
        var salesSession = await client.TokenForAsync(factory, sales);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Kazanma Olayı {token}");
        var today = factory.Today();
        var sent = await client.SentAsync(
            owner,
            customerId,
            "Olay G",
            today.AddDays(-6),
            today.AddDays(-5)
        );
        var revised = await client.RevisedAsync(owner, customerId, "Olay R", today, today);

        factory.Clock.Advance(TimeSpan.FromSeconds(10));
        var wonAt = factory.Clock.GetUtcNow();
        await client.WinOkAsync(salesSession, sent, today.AddDays(-2), QuoteWinRequests.Equal, 6);
        await client.WinOkAsync(owner, revised, today, QuoteWinRequests.OneTime);

        var events = await factory.EventsAsync(tenant, sent.Id());
        events
            .Select(e => e.Type)
            .ShouldBe([EventLogType.Created, EventLogType.Sent, EventLogType.Won]);
        var won = events[2];
        won.OrganizationId.ShouldBe(tenant.OrganizationId);
        won.EntityType.ShouldBe("quote");
        won.FromStatus.ShouldBe(QuoteStatus.Sent);
        won.ToStatus.ShouldBe(QuoteStatus.Won);
        won.Date.ShouldBe(today.AddDays(-2));
        won.JobNumber.ShouldBe("İŞ-001");
        won.AllocationTemplate.ShouldBe(AllocationTemplate.EqualInstallments);
        won.Installments.ShouldBe(6);
        won.LossReason.ShouldBeNull();
        won.RevisionNo.ShouldBeNull();
        won.UserId.ShouldBe(sales.UserId);
        won.OccurredAt.ShouldBe(wonAt);
        events
            .Take(2)
            .ShouldAllBe(e =>
                e.JobNumber == null && e.AllocationTemplate == null && e.Installments == null
            );

        var revisedWon = (await factory.EventsAsync(tenant, revised.Id())).Last();
        revisedWon.Type.ShouldBe(EventLogType.Won);
        revisedWon.FromStatus.ShouldBe(QuoteStatus.Revised);
        revisedWon.JobNumber.ShouldBe("İŞ-002");
        revisedWon.AllocationTemplate.ShouldBe(AllocationTemplate.OneTime);
        revisedWon.Installments.ShouldBe(1);

        // Geçmiş: "Kazanıldı · İŞ-001" için gereken alanlar (tüm roller okur).
        var history = await client.HistoryOkAsync(owner, sent.Id());
        history.Select(e => e.Text("type")).ShouldBe(["created", "sent", "won"]);
        history[2].Text("fromStatus").ShouldBe("sent");
        history[2].Text("toStatus").ShouldBe("won");
        history[2].Text("date").ShouldBe(today.AddDays(-2).Iso());
        history[2].Text("jobNumber").ShouldBe("İŞ-001");
        history[2].Text("template").ShouldBe("equal_installments");
        history[2].GetProperty("installments").GetInt32().ShouldBe(6);
        history[2].Text("userName").ShouldBe(sales.UserName);
        history[1].Has("jobNumber").ShouldBeFalse();
        history[1].Has("template").ShouldBeFalse();
        history[1].Has("installments").ShouldBeFalse();
        var revisedHistory = await client.HistoryOkAsync(owner, revised.Id());
        revisedHistory[^1].Text("template").ShouldBe("one_time");
        revisedHistory[^1].GetProperty("installments").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task AddJobs_EventLog_StillAppendOnly()
    {
        using var client = factory.CreateClient();
        var token = CustomerRequests.NewToken();
        var tenant = await factory.AddTenantAsync($"Salt Ekleme İş {token}", UserRole.Owner);
        var owner = await client.TokenForAsync(factory, tenant);
        var customerId = await client.CreateCustomerIdAsync(owner, $"Salt Ekleme İş {token}");
        var today = factory.Today();
        var sent = await client.SentAsync(owner, customerId, "Salt", today, today);
        await client.WinOkAsync(owner, sent, today, QuoteWinRequests.Equal, 2);
        var before = await factory.EventsAsync(tenant, sent.Id());
        before.Count.ShouldBe(3);

        // Katman b: koruyucu, yeni sütunlardaki değişikliği ve silmeyi kayıtta reddeder.
        foreach (var change in new[] { "job-number", "template", "remove" })
        {
            await factory.WithTenantDbAsync(tenant, async db =>
            {
                var entry = await db.EventLog.SingleAsync(e =>
                    e.EntityId == sent.Id() && e.Type == EventLogType.Won
                );
                switch (change)
                {
                    case "job-number":
                        db.Entry(entry).Property(e => e.JobNumber).CurrentValue = "İŞ-999";
                        break;
                    case "template":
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

        // Katman c: tetikleyici migration'dan sonra da UPDATE, DELETE ve TRUNCATE'i reddeder.
        await factory.WithTenantDbAsync(tenant, async db =>
        {
            var rows = db.EventLog.Where(e => e.EntityId == sent.Id());
            var update = await Should.ThrowAsync<PostgresException>(() =>
                rows.ExecuteUpdateAsync(s => s.SetProperty(e => e.JobNumber, "İŞ-777"))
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

        var after = await factory.EventsAsync(tenant, sent.Id());
        after
            .Select(e => (e.Id, e.Type, e.Date, e.JobNumber, e.AllocationTemplate, e.Installments))
            .ShouldBe(
                before.Select(e =>
                    (e.Id, e.Type, e.Date, e.JobNumber, e.AllocationTemplate, e.Installments)
                )
            );
        after[2].JobNumber.ShouldBe("İŞ-001");
        after[2].Installments.ShouldBe(2);
    }
}
