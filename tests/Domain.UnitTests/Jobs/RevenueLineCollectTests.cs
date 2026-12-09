using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Jobs;

namespace CompanyScorecard.Domain.UnitTests.Jobs;

/// <summary>
/// Spec 0012 — AC-1 (tam tahsilat alanları), AC-2 (kısmi tahsilat aynı dönemde böler; Σ satır = sözleşme
/// tutarı, sınır ve rastgele tutarlarla; plan R1), AC-3 (tutar sınırları), AC-4 (tarih ve not sınırları).
/// </summary>
public sealed class RevenueLineCollectTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 9);
    private static readonly DateOnly WonDate = new(2026, 11, 5);

    [Fact]
    public void Collect_Full_CollectedFieldsStored()
    {
        var job = NewJob(1_250_000.50m, 3);
        var line = job.Lines[0];
        var userId = Guid.CreateVersion7();
        var amount = line.Amount;

        var remainder = line.Collect(
            amount,
            Today,
            "  Havale, dekont 42.  ",
            userId,
            Now,
            Today,
            WonDate
        );

        remainder.ShouldBeNull();
        line.Status.ShouldBe(RevenueLineStatus.Collected);
        line.Amount.ShouldBe(amount);
        line.CollectedDate.ShouldBe(Today);
        line.CollectedNote.ShouldBe("Havale, dekont 42.");
        line.CollectedBy.ShouldBe(userId);
        line.CollectedAt.ShouldBe(Now);
        line.Period.ShouldBe(new Period(2026, 11));
        job.Lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);

        // Boş not "girilmemiş"tir; tahsil edilmiş satır yeniden tahsil edilemez.
        var other = job.Lines[1];
        other.Collect(other.Amount, Today, "   ", userId, Now, Today, WonDate).ShouldBeNull();
        other.CollectedNote.ShouldBeNull();
        Should.Throw<InvalidOperationException>(() =>
            line.Collect(0.01m, Today, null, userId, Now, Today, WonDate)
        );
        Should.Throw<ArgumentException>(() =>
            job.Lines[2].Collect(0.01m, Today, null, Guid.Empty, Now, Today, WonDate)
        );
    }

    [Fact]
    public void Collect_Partial_SplitsSamePeriod()
    {
        var job = NewJob(1_250_000.50m, 3);
        var line = job.Lines[0];
        line.Amount.ShouldBe(416_666.83m);
        var userId = Guid.CreateVersion7();

        var remainder = line.Collect(250_000.00m, Today, null, userId, Now, Today, WonDate);

        line.Status.ShouldBe(RevenueLineStatus.Collected);
        line.Amount.ShouldBe(250_000.00m);
        remainder.ShouldNotBeNull();
        remainder.Amount.ShouldBe(166_666.83m);
        remainder.Status.ShouldBe(RevenueLineStatus.Pending);
        remainder.Period.ShouldBe(line.Period);
        remainder.JobId.ShouldBe(job.Id);
        remainder.OrganizationId.ShouldBe(job.OrganizationId);
        remainder.Id.ShouldNotBe(line.Id);
        remainder.CollectedDate.ShouldBeNull();
        remainder.CollectedBy.ShouldBeNull();
        remainder.CollectedAt.ShouldBeNull();
        remainder.CollectedNote.ShouldBeNull();
        (line.Amount + remainder.Amount).ShouldBe(416_666.83m);

        // Kalan satır da kısmi tahsil edilebilir; ₺0,02'de ₺0,01 kabul.
        var second = remainder.Collect(166_666.81m, Today, null, userId, Now, Today, WonDate);
        second.ShouldNotBeNull();
        second.Amount.ShouldBe(0.02m);
        var third = second.Collect(0.01m, Today, null, userId, Now, Today, WonDate);
        third.ShouldNotBeNull();
        third.Amount.ShouldBe(0.01m);
        third.Collect(0.01m, Today, null, userId, Now, Today, WonDate).ShouldBeNull();

        var all = job.Lines.Concat([remainder, second, third]).ToList();
        all.Sum(l => l.Amount).ShouldBe(job.ContractAmount);
        all.Where(l => l.Period == line.Period).Sum(l => l.Amount).ShouldBe(416_666.83m);
    }

    /// <summary>
    /// Plan R1: 1.000 deterministik (sabit tohumlu) kısmi tahsilat zinciri; her adımda Σ satır = sözleşme
    /// tutarı, tahsil edilen ve kalan kuruşlu, kalan pozitif.
    /// </summary>
    [Fact]
    public void Collect_RandomPartialChain_SumUnchanged()
    {
        var random = new Random(20261209);
        var userId = Guid.CreateVersion7();
        for (var chain = 0; chain < 1_000; chain++)
        {
            var contract = random.Next(2, 1_000_000_000) / 100m;
            var installments = random.Next(2, 13);
            if (contract < installments * 0.01m)
            {
                continue;
            }

            var job = NewJob(contract, installments);
            var lines = job.Lines.ToList();
            for (var step = 0; step < 8; step++)
            {
                var open = lines.Where(l => l.Status == RevenueLineStatus.Pending).ToList();
                if (open.Count == 0)
                {
                    break;
                }

                var line = open[random.Next(open.Count)];
                var before = line.Amount;
                var cents = (long)(before * 100);
                var amount = random.Next(4) == 0 ? before : (1 + random.NextInt64(cents)) / 100m;

                var remainder = line.Collect(amount, Today, null, userId, Now, Today, WonDate);

                line.Amount.ShouldBe(amount);
                if (amount == before)
                {
                    remainder.ShouldBeNull();
                }
                else
                {
                    remainder.ShouldNotBeNull();
                    remainder.Amount.ShouldBe(before - amount);
                    remainder.Amount.ShouldBeGreaterThan(0m);
                    decimal.Round(remainder.Amount, 2).ShouldBe(remainder.Amount);
                    lines.Add(remainder);
                }

                lines.Sum(l => l.Amount).ShouldBe(contract, $"zincir {chain}, adım {step}");
            }
        }
    }

    [Fact]
    public void Collect_AmountBounds()
    {
        var job = NewJob(416_666.83m, 1);
        var line = job.Lines[0];

        line.CheckCollection(0.01m, Today, null, Today, WonDate).ShouldBeEmpty();
        line.CheckCollection(416_666.83m, Today, null, Today, WonDate).ShouldBeEmpty();
        line.CheckCollection(0m, Today, null, Today, WonDate)
            .ShouldBe([CollectionError.AmountNotPositive]);
        line.CheckCollection(-5m, Today, null, Today, WonDate)
            .ShouldBe([CollectionError.AmountNotPositive]);
        line.CheckCollection(416_666.84m, Today, null, Today, WonDate)
            .ShouldBe([CollectionError.AmountExceedsLine]);
        line.CheckCollection(100.005m, Today, null, Today, WonDate)
            .ShouldBe([CollectionError.TooManyDecimals]);
        line.CheckCollection(0.001m, Today, null, Today, WonDate)
            .ShouldBe([CollectionError.TooManyDecimals]);

        foreach (var invalid in new[] { 0m, -5m, 416_666.84m, 100.005m })
        {
            Should.Throw<ArgumentException>(() =>
                line.Collect(invalid, Today, null, Guid.CreateVersion7(), Now, Today, WonDate)
            );
            line.Status.ShouldBe(RevenueLineStatus.Pending);
            line.Amount.ShouldBe(416_666.83m);
        }

        var smallJob = NewJob(0.02m, 1);
        var small = smallJob.Lines[0];
        var remainder = small.Collect(
            0.01m,
            Today,
            null,
            Guid.CreateVersion7(),
            Now,
            Today,
            WonDate
        );
        remainder.ShouldNotBeNull();
        (small.Amount, remainder.Amount).ShouldBe((0.01m, 0.01m));
    }

    [Fact]
    public void Collect_DateBounds()
    {
        var job = NewJob(300m, 3);
        var line = job.Lines[2];
        line.Period.ShouldBe(new Period(2027, 1));

        // Bugün, kazanma tarihi ve satırın döneminden önceki gün (erken ödeme) kabul.
        line.CheckCollection(1m, Today, null, Today, WonDate).ShouldBeEmpty();
        line.CheckCollection(1m, WonDate, null, Today, WonDate).ShouldBeEmpty();
        line.CheckCollection(1m, new DateOnly(2026, 12, 1), null, Today, WonDate).ShouldBeEmpty();

        line.CheckCollection(1m, Today.AddDays(1), null, Today, WonDate)
            .ShouldBe([CollectionError.DateInFuture]);
        line.CheckCollection(1m, WonDate.AddDays(-1), null, Today, WonDate)
            .ShouldBe([CollectionError.DateBeforeWon]);

        line.CheckCollection(1m, Today, new string('a', 500), Today, WonDate).ShouldBeEmpty();
        line.CheckCollection(1m, Today, " " + new string('a', 500) + " ", Today, WonDate)
            .ShouldBeEmpty();
        line.CheckCollection(1m, Today, new string('a', 501), Today, WonDate)
            .ShouldBe([CollectionError.NoteTooLong]);

        line.CheckCollection(0m, Today.AddDays(1), new string('a', 501), Today, WonDate)
            .ShouldBe([
                CollectionError.AmountNotPositive,
                CollectionError.DateInFuture,
                CollectionError.NoteTooLong,
            ]);
        Should.Throw<ArgumentException>(() =>
            line.Collect(1m, Today.AddDays(1), null, Guid.CreateVersion7(), Now, Today, WonDate)
        );
        line.Status.ShouldBe(RevenueLineStatus.Pending);
    }

    /// <summary>Kazanma 2026-11-05; satırlar Kasım 2026'dan başlar.</summary>
    internal static Job NewJob(decimal contract, int installments) =>
        Job.OpenFromQuote(
            Guid.CreateVersion7(),
            new JobNumber(1),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            contract,
            WonDate,
            installments == 1 ? AllocationTemplate.OneTime : AllocationTemplate.EqualInstallments,
            installments == 1 ? null : installments,
            new Period(2026, 11),
            Now
        );
}
