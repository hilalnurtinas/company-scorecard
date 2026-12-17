using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Jobs;

namespace CompanyScorecard.Domain.UnitTests.Jobs;

/// <summary>
/// Spec 0036 — AC-2 (beş şablon tekliften açılan işle aynı yoldan; Σ satır = sözleşme), AC-3 (sözleşme tarihi sınırları,
/// 29.02.2028 alt sınırı). Teklifsiz iş AKTİF açılır, kaynak teklifi yoktur, konusu normalleştirilir; sözleşme tarihi
/// kazanma tarihinin rolündedir (<see cref="Job.WonDate"/>).
/// </summary>
public sealed class DirectJobTests
{
    // Kurumun bugünü 17.12.2026 (Europe/Istanbul).
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 17);

    public static TheoryData<string> Templates =>
        ["one_time", "equal_installments", "recurring", "recurring_open_ended", "manual"];

    [Theory]
    [MemberData(nameof(Templates))]
    public void OpenDirect_SumEqualsContract(string template)
    {
        var contractDate = new DateOnly(2026, 12, 15);
        var (input, amount, expected, contract) = Case(template);
        var organizationId = Guid.CreateVersion7();
        var customerId = Guid.CreateVersion7();

        var job = Job.OpenDirect(
            organizationId,
            new JobNumber(7),
            customerId,
            "  Kompresör   bakım sözleşmesi 2027 ",
            amount,
            contractDate,
            input,
            Now
        );

        job.IsDirect.ShouldBeTrue();
        job.QuoteId.ShouldBeNull();
        job.Subject.ShouldBe("Kompresör bakım sözleşmesi 2027");
        job.CustomerId.ShouldBe(customerId);
        job.OrganizationId.ShouldBe(organizationId);
        job.Number.ShouldBe("İŞ-007");
        job.Status.ShouldBe(JobStatus.Active);
        job.WonDate.ShouldBe(contractDate);
        job.ContractAmount.ShouldBe(contract);
        job.Lines.Select(l => (l.Period.ToString(), l.Amount)).ShouldBe(expected);
        job.Lines.ShouldAllBe(l => l.Status == RevenueLineStatus.Pending && l.JobId == job.Id);
        job.Lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);
        job.Installments.ShouldBe(expected.Length);

        // Aynı girdiyle tekliften açılan iş aynı satırları üretir (tek dağıtım yolu; plan R1).
        var won = Job.OpenFromQuote(
            organizationId,
            new JobNumber(8),
            Guid.CreateVersion7(),
            customerId,
            amount,
            contractDate,
            input,
            Now
        );
        won.Lines.Select(l => (l.Period.ToString(), l.Amount)).ShouldBe(expected);
        won.ContractAmount.ShouldBe(job.ContractAmount);
        won.MonthlyAmount.ShouldBe(job.MonthlyAmount);
        won.IsDirect.ShouldBeFalse();
        won.Subject.ShouldBeNull();
    }

    [Fact]
    public void OpenDirect_MaxAmountTimes24_SumEqualsContract()
    {
        var job = Job.OpenDirect(
            Guid.CreateVersion7(),
            new JobNumber(1),
            Guid.CreateVersion7(),
            "En büyük",
            999_999_999_999.99m,
            Today,
            new AllocationInput(AllocationTemplate.Recurring, 24, new Period(2026, 12)),
            Now
        );

        job.ContractAmount.ShouldBe(23_999_999_999_999.76m);
        job.Lines.Count.ShouldBe(24);
        job.Lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void OpenDirect_EmptySubject_Throws(string? subject) =>
        Should.Throw<ArgumentException>(() => Open(subject, Today));

    [Fact]
    public void OpenDirect_SubjectBounds()
    {
        Open(new string('k', 200), Today).Subject!.Length.ShouldBe(200);
        Should.Throw<ArgumentException>(() => Open(new string('k', 201), Today));
    }

    [Fact]
    public void OpenDirect_InvalidAllocation_Throws() =>
        Should.Throw<ArgumentException>(() =>
            Job.OpenDirect(
                Guid.CreateVersion7(),
                new JobNumber(1),
                Guid.CreateVersion7(),
                "Konu",
                100m,
                Today,
                // Başlangıç sözleşme ayından önce.
                new AllocationInput(AllocationTemplate.OneTime, null, new Period(2026, 11)),
                Now
            )
        );

    [Fact]
    public void OpenDirect_ContractDateOutOfBounds_Throws()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => Open("Konu", Today.AddDays(1)));
        Should.Throw<ArgumentOutOfRangeException>(() => Open("Konu", new DateOnly(2024, 12, 16)));
        Open("Konu", new DateOnly(2024, 12, 17)).WonDate.ShouldBe(new DateOnly(2024, 12, 17));
    }

    [Fact]
    public void ContractDate_Bounds()
    {
        ContractDate.Floor(Today).ShouldBe(new DateOnly(2024, 12, 17));
        ContractDate.Validate(Today, Today).ShouldBeNull();
        ContractDate.Validate(new DateOnly(2024, 12, 17), Today).ShouldBeNull();
        ContractDate.Validate(new DateOnly(2026, 12, 18), Today).ShouldBe(ContractDateError.Future);
        ContractDate.Validate(new DateOnly(2024, 12, 16), Today).ShouldBe(ContractDateError.TooOld);
    }

    [Fact]
    public void ContractDate_LeapDayFloor()
    {
        var leapDay = new DateOnly(2028, 2, 29);

        ContractDate.Floor(leapDay).ShouldBe(new DateOnly(2026, 2, 28));
        ContractDate.Validate(new DateOnly(2026, 2, 28), leapDay).ShouldBeNull();
        ContractDate
            .Validate(new DateOnly(2026, 2, 27), leapDay)
            .ShouldBe(ContractDateError.TooOld);
    }

    private static Job Open(string? subject, DateOnly contractDate) =>
        Job.OpenDirect(
            Guid.CreateVersion7(),
            new JobNumber(1),
            Guid.CreateVersion7(),
            subject,
            100m,
            contractDate,
            new AllocationInput(AllocationTemplate.OneTime, null, Period.FromDate(contractDate)),
            Now
        );

    private static (
        AllocationInput Input,
        decimal Amount,
        (string, decimal)[] Lines,
        decimal Contract
    ) Case(string template) =>
        template switch
        {
            "one_time" => (
                new AllocationInput(AllocationTemplate.OneTime, null, new Period(2027, 1)),
                360_000m,
                [("2027-01", 360_000m)],
                360_000m
            ),
            "equal_installments" => (
                new AllocationInput(AllocationTemplate.EqualInstallments, 3, new Period(2026, 12)),
                200m,
                [("2026-12", 66.67m), ("2027-01", 66.67m), ("2027-02", 66.66m)],
                200m
            ),
            "recurring" => (
                new AllocationInput(AllocationTemplate.Recurring, 12, new Period(2027, 1)),
                45_000m,
                [
                    .. Enumerable
                        .Range(0, 12)
                        .Select(i => (new Period(2027, 1).AddMonths(i).ToString(), 45_000m)),
                ],
                540_000m
            ),
            "recurring_open_ended" => (
                new AllocationInput(
                    AllocationTemplate.RecurringOpenEnded,
                    null,
                    new Period(2026, 12),
                    null,
                    new Period(2026, 12)
                ),
                45_000m,
                [
                    .. Enumerable
                        .Range(0, 12)
                        .Select(i => (new Period(2026, 12).AddMonths(i).ToString(), 45_000m)),
                ],
                540_000m
            ),
            _ => (
                new AllocationInput(
                    AllocationTemplate.Manual,
                    null,
                    null,
                    [
                        new ManualLineInput(new Period(2027, 3), 500_000.20m),
                        new ManualLineInput(new Period(2026, 12), 250_000m),
                    ]
                ),
                750_000.20m,
                [("2026-12", 250_000m), ("2027-03", 500_000.20m)],
                750_000.20m
            ),
        };
}
