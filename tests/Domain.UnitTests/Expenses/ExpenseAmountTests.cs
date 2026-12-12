using CompanyScorecard.Domain.Expenses;

namespace CompanyScorecard.Domain.UnitTests.Expenses;

/// <summary>Spec 0019 — AC-2 (değer sınırları; plan R8): tr-TR, 0'dan büyük, en çok 2 ondalık, üst sınır.</summary>
public sealed class ExpenseAmountTests
{
    [Theory]
    [InlineData("0,01", 0.01)]
    [InlineData("12.500,50", 12500.50)]
    [InlineData("12500,5", 12500.50)]
    [InlineData("85.000,50", 85000.50)]
    [InlineData("999.999.999.999,99", 999999999999.99)]
    [InlineData(" 4.500 ", 4500)]
    public void TryParse_Accepted(string text, decimal expected)
    {
        ExpenseAmount.TryParse(text, out var value, out var error).ShouldBeTrue(text);
        value.ShouldBe(expected);
        error.ShouldBeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("0")]
    [InlineData("0,00")]
    [InlineData("-1")]
    [InlineData("12.500,505")]
    [InlineData("1.25.000")]
    [InlineData("on iki")]
    [InlineData("12.500.50")]
    public void TryParse_Invalid(string? text)
    {
        ExpenseAmount.TryParse(text, out _, out var error).ShouldBeFalse(text);
        error.ShouldBe(ExpenseAmountError.Invalid);
    }

    [Theory]
    [InlineData("1.000.000.000.000")]
    [InlineData("1.000.000.000.000,00")]
    [InlineData("999.999.999.999.999")]
    public void TryParse_TooLarge(string text)
    {
        ExpenseAmount.TryParse(text, out _, out var error).ShouldBeFalse(text);
        error.ShouldBe(ExpenseAmountError.TooLarge);
    }

    [Fact]
    public void TryParse_UpperBoundPlusOneCent_TooLarge()
    {
        ExpenseAmount.TryParse("999.999.999.999,99", out _, out _).ShouldBeTrue();
        // ₺999.999.999.999,99 + 0,01 = 1.000.000.000.000,00
        ExpenseAmount.TryParse("1.000.000.000.000,00", out _, out var error).ShouldBeFalse();
        error.ShouldBe(ExpenseAmountError.TooLarge);
    }

    [Theory]
    [InlineData(85000.50, 85001)]
    [InlineData(85000.49, 85000)]
    [InlineData(0.50, 1)]
    public void Whole_RoundsAwayFromZero(decimal value, decimal expected) =>
        ExpenseAmount.Whole(value).ShouldBe(expected);
}
