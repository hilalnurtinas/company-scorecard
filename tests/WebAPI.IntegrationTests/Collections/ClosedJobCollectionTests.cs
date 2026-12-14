using System.Net;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.IntegrationTests.Jobs;
using CompanyScorecard.WebAPI.IntegrationTests.Quotes;

namespace CompanyScorecard.WebAPI.IntegrationTests.Collections;

/// <summary>
/// Spec 0031 — AC-6 (Req 9): TAMAMLANDI ya da İPTAL işin satırında tahsilat, önizlemesi ve tahsilatı geri alma 409
/// <c>revenue_line.job_closed</c> ile reddedilir (iletiler: "Bu iş kapalı; tahsilat yapılamaz." / "Bu iş kapalı;
/// tahsilat geri alınamaz."), hiçbir şey yazılmaz; satır panelinde iş durumu görünür.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ClosedJobCollectionTests(ApiFactory factory)
{
    private const string CollectClosed = "Bu iş kapalı; tahsilat yapılamaz.";
    private const string ReverseClosed = "Bu iş kapalı; tahsilat geri alınamaz.";

    [Fact]
    public async Task ClosedJob_CollectAndReverse_ConflictNothingWritten()
    {
        using var client = factory.CreateClient();
        var (tenant, owner, finance, customer) = await client.CollectionTenantAsync(
            factory,
            "Kapalı İş Tahsilat"
        );

        // TAMAMLANDI iş: tüm satırlar tahsil edilmiş; geri alma reddedilir.
        var (completedQuote, completedJob) = await client.NewJobAsync(owner, customer, "Tamam");
        completedJob = await client.CollectAllAsync(factory, finance, completedQuote, completedJob);
        var completed = await client.CompleteJobOkAsync(owner, completedJob);

        // İPTAL iş: bir satır tahsil edilmiş (geri alınamaz), ikisi açık (tahsil edilemez).
        var (cancelledQuote, cancelledJob) = await client.NewJobAsync(owner, customer, "İptal");
        var collectedLine = cancelledJob.JobLines()[0].Id();
        await client.CollectOkAsync(finance, collectedLine, "1000,00", factory.Today());
        var cancelled = await client.CancelJobOkAsync(
            owner,
            await client.JobOkAsync(owner, cancelledQuote.Id()),
            "Fesih"
        );
        var before = await factory.JobStateAsync(tenant);

        Guid[] reversible = [.. completed.JobLines().Select(l => l.Id()), collectedLine];
        var collectable = cancelled
            .JobLines()
            .Where(l => l.Text("status") == "cancelled")
            .Select(l => l.Id())
            .ToArray();
        collectable.Length.ShouldBe(2);

        foreach (var session in new[] { owner, finance })
        {
            foreach (var id in reversible)
            {
                var line = await client.LineOkAsync(session, id);
                line.Text("status").ShouldBe("collected");
                line.Has("reversalPreview").ShouldBeFalse();
                using var response = await client.ReverseAsync(
                    session,
                    id,
                    CollectionRequests.ReverseBody("Kapalı işte geri al", line.Version())
                );
                (
                    await response.ShouldBeProblemAsync(
                        HttpStatusCode.Conflict,
                        "revenue_line.job_closed"
                    )
                )
                    .Text("title")
                    .ShouldBe(ReverseClosed);
            }

            foreach (var id in collectable)
            {
                var line = await client.LineOkAsync(session, id);
                (line.Text("status"), line.Text("jobStatus")).ShouldBe(("cancelled", "cancelled"));
                using var collect = await client.CollectAsync(
                    session,
                    id,
                    CollectionRequests.CollectBody("1000,00", factory.Today(), line.Version())
                );
                (
                    await collect.ShouldBeProblemAsync(
                        HttpStatusCode.Conflict,
                        "revenue_line.job_closed"
                    )
                )
                    .Text("title")
                    .ShouldBe(CollectClosed);
                using var preview = await client.PreviewCollectAsync(
                    session,
                    id,
                    "1000,00",
                    factory.Today()
                );
                (
                    await preview.ShouldBeProblemAsync(
                        HttpStatusCode.Conflict,
                        "revenue_line.job_closed"
                    )
                )
                    .Text("title")
                    .ShouldBe(CollectClosed);
            }
        }

        (await factory.JobStateAsync(tenant)).ShouldBe(before);
        (await factory.ReversalsAsync(tenant)).ShouldBeEmpty();
        (await client.LineOkAsync(owner, completed.JobLines()[0].Id()))
            .Text("jobStatus")
            .ShouldBe("completed");
        await factory.ShouldKeepContractSumAsync(tenant, completed.JobId());
        await factory.ShouldKeepContractSumAsync(tenant, cancelled.JobId());
    }
}
