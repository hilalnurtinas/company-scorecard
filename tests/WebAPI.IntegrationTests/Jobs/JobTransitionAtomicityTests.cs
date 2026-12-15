using System.Net;
using System.Reflection;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyScorecard.WebAPI.IntegrationTests.Jobs;

/// <summary>
/// Spec 0031 — AC-10 (Req 11, 12; plan R4): geçişin herhangi bir parçası yazılamazsa iş AKTİF kalır ve olay yazılmaz
/// (olay eklenirken düşme; olay satırını veritabanının reddetmesi); iptal gerekçesi olay kaydında, uygulama loglarında
/// ve 400/409 hata gövdelerinde yer almaz.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class JobTransitionAtomicityTests(ApiFactory factory)
{
    [Theory]
    [InlineData("complete", "append-throws")]
    [InlineData("complete", "insert-rejected")]
    [InlineData("cancel", "append-throws")]
    [InlineData("cancel", "insert-rejected")]
    public async Task JobTransition_EventAppendFails_NothingWritten(
        string transition,
        string failure
    )
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            $"İş Atomik {transition} {failure}"
        );
        var (quote, opened) = await client.NewJobAsync(owner, customer, "Atomik");
        var job =
            transition == "complete"
                ? await client.CollectAllAsync(factory, finance, quote, opened)
                : opened;
        var before = await factory.JobStateAsync(tenant);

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
        using var response =
            transition == "complete"
                ? await failingClient.CompleteJobAsync(
                    owner,
                    job.JobId(),
                    JobRequests.CompleteBody(job.Version())
                )
                : await failingClient.CancelJobAsync(
                    owner,
                    job.JobId(),
                    JobRequests.CancelBody("Atomik gerekçe", job.Version())
                );

        await response.ShouldBeProblemAsync(HttpStatusCode.InternalServerError, "server.error");
        (await factory.JobStateAsync(tenant)).ShouldBe(before);
        var stored = await factory.StoredJobAsync(tenant, job.JobId());
        (stored.Status, stored.ClosedBy, stored.CancelReason).ShouldBe(
            (JobStatus.Active, (Guid?)null, (string?)null)
        );
        (await factory.JobEventsAsync(tenant, job.JobId())).ShouldBeEmpty();
        (await client.JobOkAsync(owner, quote.Id())).GetRawText().ShouldBe(job.GetRawText());

        // Yazılabildiğinde aynı geçiş (aynı sürümle) uygulanır.
        var done =
            transition == "complete"
                ? await client.CompleteJobOkAsync(owner, job)
                : await client.CancelJobOkAsync(owner, job, "Atomik gerekçe");
        done.Text("status").ShouldBe(transition == "complete" ? "completed" : "cancelled");
        (await factory.JobEventsAsync(tenant, job.JobId())).Count.ShouldBe(1);
        await factory.ShouldKeepContractSumAsync(tenant, job.JobId());
    }

    [Fact]
    public async Task JobTransition_ReasonNotLogged()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Gerekçe Sızmaz"
        );
        var (quote, job) = await client.NewJobAsync(owner, customer, "KVKK");
        var marker = CustomerRequests.NewToken();
        var reason = $"Gizli-iptal-gerekcesi-{marker}";

        // Hata yanıtları gerekçeyi yansıtmaz: alan hatası (uzun), eski sürüm; Satış rolü (403).
        var sales = await client.TokenForAsync(
            factory,
            await factory.AddUserAsync(tenant, $"Satış {marker}", Domain.Users.UserRole.Sales)
        );
        var rejected = new[]
        {
            (owner, reason + new string('g', 501), job.Version(), 400),
            (owner, reason, job.Version() + 1, 409),
            (sales, reason, job.Version(), 403),
        };
        foreach (var (session, text, version, status) in rejected)
        {
            using var response = await client.CancelJobAsync(
                session,
                job.JobId(),
                JobRequests.CancelBody(text, version)
            );
            ((int)response.StatusCode).ShouldBe(status);
            (await response.Content.ReadAsStringAsync()).ShouldNotContain(marker);
        }

        await client.CancelJobOkAsync(finance, job, reason);

        // Kapalı işte ikinci iptal (409 job.closed) de gerekçeyi yansıtmaz.
        using (
            var closed = await client.CancelJobAsync(
                owner,
                job.JobId(),
                JobRequests.CancelBody(
                    reason,
                    (await client.JobOkAsync(owner, quote.Id())).Version()
                )
            )
        )
        {
            closed.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await closed.Content.ReadAsStringAsync()).ShouldNotContain(marker);
        }

        // Olay kaydının hiçbir sütunu gerekçeyi taşımaz; gerekçe yalnız işin kaydında.
        List<string> rows = [];
        await factory.WithTenantDbAsync(tenant, async db =>
            rows = await db
                .Database.SqlQuery<string>(
                    $"SELECT to_jsonb(e)::text AS \"Value\" FROM event_log e WHERE e.organization_id = {tenant.OrganizationId}"
                )
                .ToListAsync()
        );
        rows.ShouldContain(r => r.Contains("\"JobCancelled\""));
        rows.ShouldAllBe(r => !r.Contains(marker));
        (await factory.StoredJobAsync(tenant, job.JobId())).CancelReason.ShouldBe(reason);

        // Uygulama logları gerekçeyi içermez.
        factory.CapturedLogs.ShouldAllBe(m => !m.Contains(marker));
    }

    /// <summary>
    /// Test-yalnız <see cref="IEventLog"/> dekoratörü: <c>append-throws</c> iş olayı eklenirken düşer;
    /// <c>insert-rejected</c> olayı var olmayan bir kullanıcıyla ekler — veritabanı iş güncellemesiyle birlikte reddeder.
    /// </summary>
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
