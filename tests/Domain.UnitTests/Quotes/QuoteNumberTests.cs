using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.Domain.UnitTests.Quotes;

/// <summary>Spec 0006, Req 2 (AC-2): <c>TKF-YYYY-NNN</c> biçimi ve yıl kurumun saat dilimine göre.</summary>
public sealed class QuoteNumberTests
{
    [Theory]
    [InlineData(2026, 1, "TKF-2026-001")]
    [InlineData(2026, 42, "TKF-2026-042")]
    [InlineData(2026, 999, "TKF-2026-999")]
    [InlineData(2026, 1000, "TKF-2026-1000")]
    [InlineData(2027, 12345, "TKF-2027-12345")]
    public void ToString_AtLeastThreeDigits(int year, int sequence, string expected) =>
        new QuoteNumber(year, sequence).ToString().ShouldBe(expected);

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_SequenceBelowOne_Throws(int sequence) =>
        Should.Throw<ArgumentOutOfRangeException>(() => new QuoteNumber(2026, sequence));

    [Fact]
    public void Year_31DecemberLastMinuteIstanbul_SameYear()
    {
        // 2026-12-31 23:59 İstanbul (UTC+3) = 20:59 UTC.
        var instant = new DateTimeOffset(2026, 12, 31, 20, 59, 0, TimeSpan.Zero);

        OrganizationClock.Year(instant).ShouldBe(2026);
        OrganizationClock.Today(instant).ShouldBe(new DateOnly(2026, 12, 31));
    }

    [Fact]
    public void Year_1JanuaryMidnightIstanbul_NewYearWhileUtcStillOldYear()
    {
        // 2027-01-01 00:00 İstanbul = 2026-12-31 21:00 UTC: UTC'ye göre hâlâ eski yıl.
        var instant = new DateTimeOffset(2026, 12, 31, 21, 0, 0, TimeSpan.Zero);

        OrganizationClock.Year(instant).ShouldBe(2027);
        OrganizationClock.Today(instant).ShouldBe(new DateOnly(2027, 1, 1));
    }

    [Fact]
    public void Create_DecemberQuoteDateInJanuary_TakesCreationYear()
    {
        var now = new DateTimeOffset(2026, 12, 31, 21, 0, 0, TimeSpan.Zero);
        var quote = Quote.Create(
            Guid.CreateVersion7(),
            new QuoteNumber(OrganizationClock.Year(now), 1),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            new QuoteContent(
                "Aralık işi",
                QuoteAmount.Parse("10"),
                new DateOnly(2026, 12, 15),
                null,
                null
            ),
            now
        );

        quote.Number.ShouldBe("TKF-2027-001");
        quote.Year.ShouldBe(2027);
        quote.Sequence.ShouldBe(1);
        quote.CurrentRevision.QuoteDate.ShouldBe(new DateOnly(2026, 12, 15));
    }

    [Fact]
    public void Create_NumberYearOtherThanCreationYear_Throws()
    {
        var now = new DateTimeOffset(2026, 12, 31, 21, 0, 0, TimeSpan.Zero);

        Should.Throw<ArgumentException>(() =>
            Quote.Create(
                Guid.CreateVersion7(),
                new QuoteNumber(2026, 1),
                Guid.CreateVersion7(),
                Guid.CreateVersion7(),
                new QuoteContent(
                    "Konu",
                    QuoteAmount.Parse("10"),
                    new DateOnly(2026, 12, 15),
                    null,
                    null
                ),
                now
            )
        );
    }
}
