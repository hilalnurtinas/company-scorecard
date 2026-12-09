using System.Text;
using CompanyScorecard.Domain.Jobs;

namespace CompanyScorecard.Domain.UnitTests.Jobs;

/// <summary>
/// Spec 0011 — AC-9 (Req 9, BR-16): <c>İŞ-NNN</c> biçimi, 999'dan sonra <c>İŞ-1000</c>; metin NFC.
/// </summary>
public sealed class JobNumberTests
{
    [Theory]
    [InlineData(1, "İŞ-001")]
    [InlineData(2, "İŞ-002")]
    [InlineData(42, "İŞ-042")]
    [InlineData(999, "İŞ-999")]
    [InlineData(1000, "İŞ-1000")]
    [InlineData(12345, "İŞ-12345")]
    public void ToString_AtLeastThreeDigits(int sequence, string expected)
    {
        var text = new JobNumber(sequence).ToString();

        text.ShouldBe(expected.Normalize(NormalizationForm.FormC));
        text.IsNormalized(NormalizationForm.FormC).ShouldBeTrue();
        text.Length.ShouldBeLessThanOrEqualTo(JobNumber.MaxLength);
    }

    [Fact]
    public void Prefix_TurkishCapitalsNfc_CultureIndependent()
    {
        JobNumber.Prefix.ShouldBe("İŞ");
        new JobNumber(7).ToString().StartsWith("İŞ-", StringComparison.Ordinal).ShouldBeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_SequenceBelowOne_Throws(int sequence) =>
        Should.Throw<ArgumentOutOfRangeException>(() => new JobNumber(sequence));
}
