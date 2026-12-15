using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Jobs;

namespace CompanyScorecard.Domain.UnitTests.Jobs;

/// <summary>
/// Spec 0011 — AC-1, AC-5, AC-6 (Req 7, 8): iş AKTİF açılır, satırlar BEKLİYOR ve Σ = sözleşme tutarı;
/// kurala aymayan dağıtımla iş açılmaz.
/// </summary>
public sealed class JobTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly WonDate = new(2026, 12, 6);

    [Fact]
    public void OpenFromQuote_EqualInstallments_ActiveWithPendingLines()
    {
        var organizationId = Guid.CreateVersion7();
        var quoteId = Guid.CreateVersion7();
        var customerId = Guid.CreateVersion7();

        var job = Job.OpenFromQuote(
            organizationId,
            new JobNumber(1),
            quoteId,
            customerId,
            200m,
            WonDate,
            AllocationTemplate.EqualInstallments,
            3,
            new Period(2026, 12),
            Now
        );

        job.Id.Version.ShouldBe(7);
        job.OrganizationId.ShouldBe(organizationId);
        job.Number.ShouldBe("İŞ-001");
        job.Sequence.ShouldBe(1);
        job.QuoteId.ShouldBe(quoteId);
        job.CustomerId.ShouldBe(customerId);
        job.ContractAmount.ShouldBe(200m);
        job.WonDate.ShouldBe(WonDate);
        job.Status.ShouldBe(JobStatus.Active);
        job.Template.ShouldBe(AllocationTemplate.EqualInstallments);
        job.Installments.ShouldBe(3);
        job.StartPeriod.ShouldBe(new Period(2026, 12));
        job.Lines.Select(l => (l.Period.ToString(), l.Amount))
            .ShouldBe([("2026-12", 66.67m), ("2027-01", 66.67m), ("2027-02", 66.66m)]);
        job.Lines.ShouldAllBe(l =>
            l.Status == RevenueLineStatus.Pending
            && l.JobId == job.Id
            && l.OrganizationId == organizationId
        );
        job.Lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);
    }

    [Fact]
    public void OpenFromQuote_OneTime_InstallmentsOne()
    {
        var job = Job.OpenFromQuote(
            Guid.CreateVersion7(),
            new JobNumber(5),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            1_250_000.50m,
            WonDate,
            AllocationTemplate.OneTime,
            null,
            new Period(2027, 2),
            Now
        );

        job.Installments.ShouldBe(1);
        job.Lines.Single().Amount.ShouldBe(1_250_000.50m);
        job.Lines.Single().Period.ShouldBe(new Period(2027, 2));
    }

    [Fact]
    public void OpenFromQuote_InvalidAllocation_Throws()
    {
        Should.Throw<ArgumentException>(() =>
            Job.OpenFromQuote(
                Guid.CreateVersion7(),
                new JobNumber(1),
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                0.05m,
                WonDate,
                AllocationTemplate.EqualInstallments,
                6,
                new Period(2026, 12),
                Now
            )
        );
    }

    // Spec 0032 AC-2: sözleşme tutarı plandan (bedel × ay); taksit = ay sayısı.
    [Fact]
    public void OpenFromQuote_Recurring_ContractAmountTimesMonths()
    {
        var job = Job.OpenFromQuote(
            Guid.CreateVersion7(),
            new JobNumber(2),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            45_000m,
            WonDate,
            new AllocationInput(AllocationTemplate.Recurring, 12, new Period(2026, 12)),
            Now
        );

        job.Template.ShouldBe(AllocationTemplate.Recurring);
        job.ContractAmount.ShouldBe(540_000m);
        job.Installments.ShouldBe(12);
        job.StartPeriod.ShouldBe(new Period(2026, 12));
        job.Lines.Count.ShouldBe(12);
        job.Lines.ShouldAllBe(l => l.Amount == 45_000m && l.Status == RevenueLineStatus.Pending);
        job.Lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);
    }

    // Spec 0032 AC-4: elle satırlar dönem sırasıyla; başlangıç dönemi ilk satırın dönemi.
    [Fact]
    public void OpenFromQuote_Manual_SortedLinesStartPeriodFirst()
    {
        var job = Job.OpenFromQuote(
            Guid.CreateVersion7(),
            new JobNumber(3),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            1_250_000.50m,
            WonDate,
            new AllocationInput(
                AllocationTemplate.Manual,
                null,
                null,
                [
                    new ManualLineInput(new Period(2027, 3), 875_000.35m),
                    new ManualLineInput(new Period(2026, 12), 375_000.15m),
                ]
            ),
            Now
        );

        job.Template.ShouldBe(AllocationTemplate.Manual);
        job.ContractAmount.ShouldBe(1_250_000.50m);
        job.Installments.ShouldBe(2);
        job.StartPeriod.ShouldBe(new Period(2026, 12));
        job.Lines.Select(l => (l.Period.ToString(), l.Amount))
            .ShouldBe([("2026-12", 375_000.15m), ("2027-03", 875_000.35m)]);
    }

    // Spec 0032 Req 9: toplamı tutmayan elle plan hiçbir yoldan iş açmaz.
    [Fact]
    public void OpenFromQuote_Manual_TotalMismatch_Throws()
    {
        Should.Throw<ArgumentException>(() =>
            Job.OpenFromQuote(
                Guid.CreateVersion7(),
                new JobNumber(1),
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                100m,
                WonDate,
                new AllocationInput(
                    AllocationTemplate.Manual,
                    null,
                    null,
                    [new ManualLineInput(new Period(2026, 12), 99.99m)]
                ),
                Now
            )
        );
    }
}
