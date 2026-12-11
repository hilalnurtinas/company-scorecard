using System.Net;
using System.Reflection;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyScorecard.WebAPI.IntegrationTests.Expenses;

/// <summary>Spec 0019 — AC-10 (hep-ya-hiç): olay yazılamazsa gider, kural ve atlama hiçbiri yazılmaz.</summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ExpenseAtomicityTests(ApiFactory factory)
{
    [Theory]
    [InlineData("append-throws")]
    [InlineData("insert-rejected")]
    public async Task AddExpense_EventWriteFails_NothingWritten(string failure)
    {
        using var client = factory.CreateClient();
        var (tenant, owner) = await client.ExpenseTenantAsync(factory, $"Gider Olay {failure}");
        var category = (await client.CategoryIdsAsync(owner))["Pazarlama"];
        var existing = await client.CreateOkAsync(
            owner,
            "2026-11-01",
            category,
            "1.000",
            null,
            repeat: true
        );
        var ruleId = existing.GetProperty("recurrenceId").GetGuid();
        var before = (await client.MonthOkAsync(owner, "2026-11")).GetRawText();
        var beforeDecember = (await client.MonthOkAsync(owner, "2026-12")).GetRawText();
        using var ruleResponse = await client.RecurrenceAsync(owner, ruleId);
        var ruleVersion = (await ruleResponse.ReadElementAsync()).Ver();
        var count = await factory.ExpenseCountAsync(tenant);
        var events = (await factory.ExpenseEventsAsync(tenant)).Count;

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
        var attempts = new Func<Task<HttpResponseMessage>>[]
        {
            () =>
                failingClient.CreateAsync(
                    owner,
                    ExpenseRequests.Body("2026-11-02", category, "5", null, repeat: true)
                ),
            () =>
                failingClient.UpdateAsync(
                    owner,
                    existing.Id(),
                    "2026-11-03",
                    category,
                    "7",
                    null,
                    existing.Ver()
                ),
            () => failingClient.DeleteAsync(owner, existing.Id(), existing.Ver()),
            () => failingClient.ConfirmAsync(owner, ruleId, "2026-12"),
            () =>
                failingClient.UpdateRecurrenceAsync(
                    owner,
                    ruleId,
                    category,
                    "9",
                    null,
                    null,
                    ruleVersion
                ),
        };
        foreach (var attempt in attempts)
        {
            using var response = await attempt();
            await response.ShouldBeProblemAsync(HttpStatusCode.InternalServerError, "server.error");
        }

        (await client.MonthOkAsync(owner, "2026-11")).GetRawText().ShouldBe(before);
        (await client.MonthOkAsync(owner, "2026-12")).GetRawText().ShouldBe(beforeDecember);
        (await factory.ExpenseCountAsync(tenant)).ShouldBe(count);
        (await factory.ExpenseEventsAsync(tenant)).Count.ShouldBe(events);
    }

    private sealed class FailingEventLog(IEventLog inner, string failure) : IEventLog
    {
        public void Append(EventLogEntry entry)
        {
            if (failure == "append-throws")
            {
                throw new InvalidOperationException("Test: gider olayı yazılamadı.");
            }

            typeof(EventLogEntry)
                .GetProperty(
                    nameof(EventLogEntry.UserId),
                    BindingFlags.Public | BindingFlags.Instance
                )!
                .SetValue(entry, Guid.CreateVersion7());
            inner.Append(entry);
        }

        public Task<IReadOnlyList<EventLogView>> ListForQuoteAsync(
            Guid quoteId,
            CancellationToken cancellationToken
        ) => inner.ListForQuoteAsync(quoteId, cancellationToken);
    }
}
