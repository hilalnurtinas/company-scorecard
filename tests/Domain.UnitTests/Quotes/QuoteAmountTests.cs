using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.Domain.UnitTests.Quotes;

/// <summary>Spec 0006, Req 1 ve 3 (AC-3, AC-4): tr-TR ayrıştırma, sınırlar, kuruş ve yuvarlama.</summary>
public sealed class QuoteAmountTests
{
    [Theory]
    [InlineData("1.250.000,50", "1250000.50")]
    [InlineData("1250000,5", "1250000.50")]
    [InlineData("1250000", "1250000.00")]
    [InlineData("1.250.000", "1250000.00")]
    [InlineData("  12,3 ", "12.30")]
    [InlineData("0,01", "0.01")]
    [InlineData("999.999.999.999,99", "999999999999.99")]
    [InlineData("999999999999,99", "999999999999.99")]
    [InlineData("100", "100.00")]
    public void TryParse_TurkishFormat_Accepted(string text, string expected)
    {
        QuoteAmount.TryParse(text, out var amount, out var error).ShouldBeTrue();
        error.ShouldBeNull();
        amount.ToInvariantString().ShouldBe(expected);
    }

    [Theory]
    [InlineData(null, QuoteAmountError.Empty)]
    [InlineData("", QuoteAmountError.Empty)]
    [InlineData("   ", QuoteAmountError.Empty)]
    [InlineData("1,250,000.50", QuoteAmountError.Format)]
    [InlineData("1.250.000.50", QuoteAmountError.Format)]
    [InlineData("1250000.50", QuoteAmountError.Format)]
    [InlineData("1.25.000", QuoteAmountError.Format)]
    [InlineData("12 500", QuoteAmountError.Format)]
    [InlineData("₺1.250", QuoteAmountError.Format)]
    [InlineData(",50", QuoteAmountError.Format)]
    [InlineData("1,", QuoteAmountError.Format)]
    [InlineData("abc", QuoteAmountError.Format)]
    [InlineData("١٢٣", QuoteAmountError.Format)]
    [InlineData("1,005", QuoteAmountError.TooManyDecimals)]
    [InlineData("1.250.000,505", QuoteAmountError.TooManyDecimals)]
    [InlineData("0", QuoteAmountError.NotPositive)]
    [InlineData("0,00", QuoteAmountError.NotPositive)]
    [InlineData("-5", QuoteAmountError.NotPositive)]
    [InlineData("-1.250,50", QuoteAmountError.NotPositive)]
    [InlineData("1.000.000.000.000,00", QuoteAmountError.TooLarge)]
    [InlineData("999.999.999.999,991", QuoteAmountError.TooManyDecimals)]
    [InlineData("99999999999999999999999999999999", QuoteAmountError.TooLarge)]
    public void TryParse_Invalid_RejectedWithReason(string? text, QuoteAmountError expected)
    {
        QuoteAmount.TryParse(text, out _, out var error).ShouldBeFalse();
        error.ShouldBe(expected);
    }

    [Theory]
    [InlineData("1.250.000,50", "1250001")]
    [InlineData("1.250.000,49", "1250000")]
    [InlineData("0,50", "1")]
    [InlineData("0,49", "0")]
    [InlineData("2,5", "3")]
    [InlineData("3,5", "4")]
    [InlineData("999.999.999.999,99", "1000000000000")]
    public void Whole_HalfKurusUp_AwayFromZero(string text, string expectedWhole)
    {
        var amount = QuoteAmount.Parse(text);

        amount.WholeToInvariantString().ShouldBe(expectedWhole);
    }

    [Fact]
    public void Value_KeepsKurusExactly()
    {
        var amount = QuoteAmount.Parse("1.250.000,50");

        amount.Value.ShouldBe(1_250_000.50m);
        amount.ToInvariantString().ShouldBe("1250000.50");
        amount.WholeToInvariantString().ShouldBe("1250001");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-0.01")]
    [InlineData("1000000000000.00")]
    [InlineData("1.005")]
    public void Constructor_OutOfRules_Throws(string value) =>
        Should.Throw<ArgumentOutOfRangeException>(() =>
            new QuoteAmount(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture))
        );

    [Fact]
    public void Formatting_IndependentOfCurrentCulture()
    {
        // Test derlemesi tr-TR ile çalışır (TestEnvironment); çıktı yine de değişmez kültürdedir.
        System.Globalization.CultureInfo.CurrentCulture.Name.ShouldBe("tr-TR");

        QuoteAmount.Parse("1.234,56").ToInvariantString().ShouldBe("1234.56");
    }
}
