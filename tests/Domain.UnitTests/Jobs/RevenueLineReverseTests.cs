using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Jobs;

namespace CompanyScorecard.Domain.UnitTests.Jobs;

/// <summary>
/// Spec 0013 — AC-1 (geri alınan satır BEKLİYOR, tahsilat alanları kalkar, tutar ve dönem değişmez), AC-2
/// (bölünmüş satır birleşmez; rastgele tahsil/geri al dizilerinde Σ satır = sözleşme tutarı; plan R1), AC-6
/// (gerekçe sınırları).
/// </summary>
public sealed class RevenueLineReverseTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 10);
    private static readonly DateOnly WonDate = new(2026, 11, 5);

    [Fact]
    public void Reverse_Collected_BecomesPendingFieldsCleared()
    {
        var job = RevenueLineCollectTests.NewJob(1_250_000.50m, 3);
        var line = job.Lines[1];
        var collector = Guid.CreateVersion7();
        var reverser = Guid.CreateVersion7();
        var amount = line.Amount;
        var collectedAt = Now.AddDays(-3);
        line.Collect(
                amount,
                new DateOnly(2026, 12, 2),
                " Havale 42 ",
                collector,
                collectedAt,
                Today,
                WonDate
            )
            .ShouldBeNull();

        var reversal = line.ReverseCollection("  Yanlış satıra girildi.  ", reverser, Now);

        line.Status.ShouldBe(RevenueLineStatus.Pending);
        line.CollectedDate.ShouldBeNull();
        line.CollectedNote.ShouldBeNull();
        line.CollectedBy.ShouldBeNull();
        line.CollectedAt.ShouldBeNull();
        line.Amount.ShouldBe(amount);
        line.Period.ShouldBe(new Period(2026, 12));
        line.JobId.ShouldBe(job.Id);
        job.Lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);

        reversal.Id.Version.ShouldBe(7);
        reversal.OrganizationId.ShouldBe(line.OrganizationId);
        reversal.RevenueLineId.ShouldBe(line.Id);
        reversal.Reason.ShouldBe("Yanlış satıra girildi.");
        reversal.CollectedNote.ShouldBe("Havale 42");
        reversal.Amount.ShouldBe(amount);
        reversal.CollectedDate.ShouldBe(new DateOnly(2026, 12, 2));
        reversal.ReversedBy.ShouldBe(reverser);
        reversal.ReversedAt.ShouldBe(Now);

        // Geri alma kaydında değiştiren metot ve dışarıya açık setter yoktur (salt ekleme).
        typeof(CollectionReversal)
            .GetProperties()
            .ShouldAllBe(p => p.SetMethod == null || !p.SetMethod.IsPublic);
        typeof(CollectionReversal)
            .GetMethods(
                System.Reflection.BindingFlags.Public
                    | System.Reflection.BindingFlags.Instance
                    | System.Reflection.BindingFlags.DeclaredOnly
            )
            .Where(m => !m.IsSpecialName)
            .ShouldBeEmpty();

        // Tahsil edilmemiş satır geri alınamaz; boş kullanıcı ve kurala uymayan gerekçe reddedilir.
        Should.Throw<InvalidOperationException>(() =>
            line.ReverseCollection("Tekrar", reverser, Now)
        );
        Should.Throw<InvalidOperationException>(() =>
            job.Lines[2].ReverseCollection("Hiç tahsil edilmedi", reverser, Now)
        );
        var other = job.Lines[0];
        other.Collect(other.Amount, Today, null, collector, Now, Today, WonDate);
        Should.Throw<ArgumentException>(() => other.ReverseCollection("Gerekçe", Guid.Empty, Now));
        Should.Throw<ArgumentException>(() => other.ReverseCollection("   ", reverser, Now));
        Should.Throw<ArgumentException>(() =>
            other.ReverseCollection(new string('g', 501), reverser, Now)
        );
        other.Status.ShouldBe(RevenueLineStatus.Collected);
        other.CollectedDate.ShouldBe(Today);

        // Geri alınan satır yeniden tahsil edilir (spec 0012 kurallarıyla) ve yeniden geri alınır.
        line.Collect(amount, Today, null, collector, Now, Today, WonDate).ShouldBeNull();
        line.Status.ShouldBe(RevenueLineStatus.Collected);
        line.ReverseCollection("İkinci kez", reverser, Now).CollectedNote.ShouldBeNull();
        line.Status.ShouldBe(RevenueLineStatus.Pending);
    }

    [Fact]
    public void Reverse_SplitLine_NoMerge()
    {
        var job = RevenueLineCollectTests.NewJob(1_250_000.50m, 3);
        var lines = job.Lines.ToList();
        var line = lines[0];
        line.Amount.ShouldBe(416_666.83m);
        var userId = Guid.CreateVersion7();
        var remainder = line.Collect(250_000m, Today, null, userId, Now, Today, WonDate)!;
        lines.Add(remainder);
        remainder.Amount.ShouldBe(166_666.83m);

        // Kısmi tahsilatın geri alınması: satır 250.000,00 ile BEKLİYOR, kalan satır olduğu gibi.
        var reversal = line.ReverseCollection("Tutar yanlış", userId, Now);

        reversal.Amount.ShouldBe(250_000m);
        line.Amount.ShouldBe(250_000m);
        line.Status.ShouldBe(RevenueLineStatus.Pending);
        remainder.Amount.ShouldBe(166_666.83m);
        remainder.Status.ShouldBe(RevenueLineStatus.Pending);
        remainder.Period.ShouldBe(line.Period);
        lines.Count.ShouldBe(4);
        lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);

        // Kalan satır tahsil edilmişse de değişmez; kalan satırın tahsilatı tek başına geri alınır.
        line.Collect(250_000m, Today, null, userId, Now, Today, WonDate).ShouldBeNull();
        remainder.Collect(166_666.83m, Today, null, userId, Now, Today, WonDate).ShouldBeNull();
        line.ReverseCollection("Yine yanlış", userId, Now);
        remainder.Status.ShouldBe(RevenueLineStatus.Collected);
        remainder.Amount.ShouldBe(166_666.83m);
        remainder.ReverseCollection("Kalan da yanlış", userId, Now).Amount.ShouldBe(166_666.83m);
        remainder.Status.ShouldBe(RevenueLineStatus.Pending);
        line.Status.ShouldBe(RevenueLineStatus.Pending);
        line.Amount.ShouldBe(250_000m);
        lines.Count.ShouldBe(4);
        lines.Sum(l => l.Amount).ShouldBe(job.ContractAmount);
    }

    /// <summary>
    /// Plan R1: 1.000 deterministik (sabit tohumlu) tahsil / kısmi tahsil / geri al dizisi; her adımda Σ
    /// satır = sözleşme tutarı, geri almada satırın tutarı ve dönemi aynı, satır sayısı değişmez.
    /// </summary>
    [Fact]
    public void Reverse_RandomCollectReverseChain_SumUnchanged()
    {
        var random = new Random(20261210);
        var userId = Guid.CreateVersion7();
        var reversals = 0;
        for (var chain = 0; chain < 1_000; chain++)
        {
            var contract = random.Next(2, 1_000_000_000) / 100m;
            var installments = random.Next(1, 13);
            if (contract < installments * 0.01m)
            {
                continue;
            }

            var job = RevenueLineCollectTests.NewJob(contract, installments);
            var lines = job.Lines.ToList();
            for (var step = 0; step < 12; step++)
            {
                var line = lines[random.Next(lines.Count)];
                var before = (line.Amount, line.Period, lines.Count);
                if (line.Status == RevenueLineStatus.Collected)
                {
                    var reversal = line.ReverseCollection($"Gerekçe {step}", userId, Now);
                    reversals++;
                    reversal.Amount.ShouldBe(before.Amount);
                    line.Status.ShouldBe(RevenueLineStatus.Pending);
                    (line.Amount, line.Period, lines.Count).ShouldBe(before);
                }
                else
                {
                    var cents = (long)(line.Amount * 100);
                    var amount =
                        random.Next(3) == 0 ? line.Amount : (1 + random.NextInt64(cents)) / 100m;
                    var remainder = line.Collect(amount, Today, null, userId, Now, Today, WonDate);
                    if (remainder is not null)
                    {
                        lines.Add(remainder);
                    }
                }

                lines.Sum(l => l.Amount).ShouldBe(contract, $"zincir {chain}, adım {step}");
            }
        }

        reversals.ShouldBeGreaterThan(1_000);
    }

    [Theory]
    [InlineData(null, ReversalReasonError.Missing)]
    [InlineData("", ReversalReasonError.Missing)]
    [InlineData("   ", ReversalReasonError.Missing)]
    [InlineData("\t\n ", ReversalReasonError.Missing)]
    [InlineData("a", null)]
    [InlineData("  Yanlış tutar  ", null)]
    public void CheckReason_Bounds(string? reason, ReversalReasonError? expected)
    {
        RevenueLine.CheckReason(reason).ShouldBe(expected);

        // 500 karakter kabul, 501 ret; uzunluk kırpılmış metne bakar.
        RevenueLine.CheckReason(new string('g', 500)).ShouldBeNull();
        RevenueLine.CheckReason("  " + new string('g', 500) + "  ").ShouldBeNull();
        RevenueLine.CheckReason(new string('g', 501)).ShouldBe(ReversalReasonError.TooLong);
        RevenueLine.ReasonMaxLength.ShouldBe(500);
    }
}
