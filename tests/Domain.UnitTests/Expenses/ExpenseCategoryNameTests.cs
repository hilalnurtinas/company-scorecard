using CompanyScorecard.Domain.Expenses;

namespace CompanyScorecard.Domain.UnitTests.Expenses;

/// <summary>Spec 0019 — AC-5 (kategori adı: 1–60, kırpılır, tr-TR büyük/küçük harf duyarsız benzersizlik; plan R8).</summary>
public sealed class ExpenseCategoryNameTests
{
    [Fact]
    public void TryCreate_TrimsAndBounds()
    {
        ExpenseCategoryName.TryCreate("  Seyahat  ", out var name).ShouldBeTrue();
        name.Value.ShouldBe("Seyahat");
        ExpenseCategoryName.TryCreate(new string('a', 60), out _).ShouldBeTrue();
        ExpenseCategoryName.TryCreate(new string('a', 61), out _).ShouldBeFalse();
        ExpenseCategoryName.TryCreate("", out _).ShouldBeFalse();
        ExpenseCategoryName.TryCreate("   ", out _).ShouldBeFalse();
        ExpenseCategoryName.TryCreate(null, out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("personel", "PERSONEL")]
    [InlineData("ılık", "ILIK")]
    [InlineData("istanbul", "İstanbul")]
    [InlineData("İSTANBUL", "istanbul")]
    [InlineData("Taşeron / dış hizmet", "TAŞERON / DIŞ HİZMET")]
    public void Normalized_TurkishCaseInsensitive(string left, string right) =>
        ExpenseCategoryName
            .Create(left)
            .Normalized.ShouldBe(ExpenseCategoryName.Create(right).Normalized);

    [Fact]
    public void Normalized_DistinguishesDotlessAndDottedI() =>
        ExpenseCategoryName
            .Create("ilik")
            .Normalized.ShouldNotBe(ExpenseCategoryName.Create("ılık").Normalized);

    [Fact]
    public void Category_RenameKeepsId()
    {
        var now = new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
        var category = ExpenseCategory.Create(
            Guid.CreateVersion7(),
            ExpenseCategoryName.Create("Seyahat"),
            now
        );
        var id = category.Id;
        category.Rename(ExpenseCategoryName.Create("Seyahat ve konaklama"));
        category.Id.ShouldBe(id);
        category.Name.ShouldBe("Seyahat ve konaklama");
        category.NormalizedName.ShouldBe("SEYAHAT VE KONAKLAMA");
    }

    [Fact]
    public void Defaults_FourInOrder() =>
        ExpenseCategory.Defaults.ShouldBe([
            "Personel",
            "Taşeron / dış hizmet",
            "Ofis ve operasyon",
            "Pazarlama",
        ]);
}
