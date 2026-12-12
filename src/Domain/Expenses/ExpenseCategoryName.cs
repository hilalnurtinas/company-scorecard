using System.Globalization;

namespace CompanyScorecard.Domain.Expenses;

/// <summary>
/// Gider kategorisinin adı (spec 0019 Req 5): baştaki ve sondaki boşluk atılır, 1–<see cref="MaxLength"/>
/// karakter. Kurum içinde benzersizlik <see cref="Normalized"/> üzerindendir: tr-TR büyük harf — büyük/küçük
/// harf ve "ı/I", "i/İ" farkı duyarsız (plan R8).
/// </summary>
public readonly record struct ExpenseCategoryName
{
    public const int MaxLength = 60;

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    private ExpenseCategoryName(string value)
    {
        Value = value;
        Normalized = value.ToUpper(Turkish);
    }

    public string Value { get; }

    public string Normalized { get; }

    public static bool TryCreate(string? text, out ExpenseCategoryName name)
    {
        var trimmed = text?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxLength)
        {
            name = default;
            return false;
        }

        name = new ExpenseCategoryName(trimmed);
        return true;
    }

    public static ExpenseCategoryName Create(string text) =>
        TryCreate(text, out var name)
            ? name
            : throw new ArgumentException("Kategori adı geçersiz.", nameof(text));

    public override string ToString() => Value;
}
