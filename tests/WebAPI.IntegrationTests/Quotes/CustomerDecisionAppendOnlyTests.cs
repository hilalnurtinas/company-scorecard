using System.Net;
using System.Net.Http.Json;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.Persistence.Interceptors;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CompanyScorecard.WebAPI.IntegrationTests.Quotes;

/// <summary>
/// Spec 0030 AC-6: müşteri kararı salt eklemedir — EF tarafında <see cref="AppendOnlyGuard"/> güncelleme ve silmeyi,
/// veritabanında tetikleyici UPDATE, DELETE ve TRUNCATE'i reddeder; karar değişmeden kalır. Kurum silme yolunun
/// istisnası <c>OrganizationPurgeTests</c>'tedir. Ham SQL denemeleri geri alınan işlemlerde yapılır.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class CustomerDecisionAppendOnlyTests(ApiFactory factory)
{
    [Fact]
    public async Task Decision_cannot_be_changed_or_deleted()
    {
        using var client = factory.CreateClient();
        var owner = await factory.AddTenantAsync(
            $"Karar Salt Ekleme {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        var session = await client.TokenForAsync(factory, owner);
        var customer = (
            await client.CreateCustomerOkAsync(session, new { title = "Salt Ekleme Ltd." })
        ).Id();
        var today = factory.Today();
        var sent = await client.SentAsync(session, customer, "Salt ekleme", today, today);
        var token = (await QuoteShareLinkTests.CreateLinkOkAsync(client, session, sent.Id())).Text(
            "token"
        );
        using (
            var response = await factory
                .CreateClient()
                .PostAsJsonAsync(
                    "/api/shared-quotes/decision",
                    new
                    {
                        token,
                        decision = "reject",
                        name = "Asıl Ad",
                        reason = "Asıl gerekçe",
                        confirmed = true,
                    }
                )
        )
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        // EF: koruyucu güncellemeyi ve silmeyi kayıt anında reddeder.
        await factory.WithTenantDbAsync(owner, async db =>
        {
            var decision = await db.CustomerDecisions.SingleAsync(d => d.QuoteId == sent.Id());
            db.Entry(decision).Property(d => d.Name).CurrentValue = "Değişti";
            var update = await Should.ThrowAsync<InvalidOperationException>(() =>
                db.SaveChangesAsync()
            );
            update.Message.ShouldBe(AppendOnlyGuard.CustomerDecisionMessage);
            db.ChangeTracker.Clear();
            db.CustomerDecisions.Remove(
                await db.CustomerDecisions.SingleAsync(d => d.QuoteId == sent.Id())
            );
            var delete = await Should.ThrowAsync<InvalidOperationException>(() =>
                db.SaveChangesAsync()
            );
            delete.Message.ShouldBe(AppendOnlyGuard.CustomerDecisionMessage);
        });

        // Veritabanı: tetikleyici UPDATE, DELETE ve TRUNCATE'i reddeder.
        string? connectionString = null;
        await factory.WithTenantDbAsync(owner, db =>
        {
            connectionString = db.Database.GetConnectionString();
            return Task.CompletedTask;
        });
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        foreach (
            var sql in new[]
            {
                "UPDATE customer_decisions SET name = 'Değişti' WHERE quote_id = @id",
                "UPDATE customer_decisions SET kind = 'Approved', reason = NULL WHERE quote_id = @id",
                "DELETE FROM customer_decisions WHERE quote_id = @id",
                "TRUNCATE customer_decisions",
            }
        )
        {
            await using var transaction = await connection.BeginTransactionAsync();
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue("id", sent.Id());
            var error = await Should.ThrowAsync<PostgresException>(
                () => command.ExecuteNonQueryAsync(),
                sql
            );
            error.SqlState.ShouldBe("P0001", sql);
            error.MessageText.ShouldContain("append-only");
            await transaction.RollbackAsync();
        }

        await factory.WithTenantDbAsync(owner, async db =>
        {
            var decision = await db
                .CustomerDecisions.AsNoTracking()
                .SingleAsync(d => d.QuoteId == sent.Id());
            decision.Name.ShouldBe("Asıl Ad");
            decision.Reason.ShouldBe("Asıl gerekçe");
            decision.Kind.ShouldBe(Domain.Quotes.CustomerDecisionKind.Rejected);
        });
    }
}
