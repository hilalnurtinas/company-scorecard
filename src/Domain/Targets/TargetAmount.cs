using System.Globalization;
using System.Text.RegularExpressions;

namespace CompanyScorecard.Domain.Targets;

/// <summary>Hedef tutarının neden kabul edilmediği (alan mesajı seçimi için; değer içermez).</summary>
public enum TargetAmountError
{
    /// <summary>Boş, sayı değil, kuruşlu, yanlış gruplanmış, 0 ya da negatif.</summary>
    Invalid = 1,

    /// <summary><see cref="TargetAmount.Max"/>'ı aşıyor.</summary>
    TooLarge,
}

/// <summary>
/// Hedef tutarı (spec 0015 Req 7, BR-10): pozitif, kuruşsuz TL tutarı, 1 … <see cref="Max"/>. Girdi yalnız
/// tr-TR kuruşsuz biçimdir; bin ayracı (nokta, üçlü gruplar) isteğe bağlıdır: <c>450.000</c> ve
/// <c>450000</c> aynıdır. Kuruş (<c>450.000,50</c>), yanlış gruplama (<c>45.00</c>), 0, negatif ve sayı
/// olmayan değer <see cref="TargetAmountError.Invalid"/>; üst sınırı aşan değer
/// <see cref="TargetAmountError.TooLarge"/>. Sunucu ayrıştırır; önyüz çevirmez (plan R8).
/// </summary>
public readonly partial record struct TargetAmount
{
    public static readonly decimal Max = 999_999_999_999m;

    /// <summary>Girdi metninin üst sınırı (ayrıştırma maliyetini sınırlar).</summary>
    public const int MaxInputLength = 64;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public TargetAmount(decimal value)
    {
        if (Validate(value) is { } error)
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                error == TargetAmountError.TooLarge
                    ? "Hedef üst sınırı aşıyor."
                    : "Hedef 0'dan büyük, kuruşsuz bir tutar olmalı."
            );
        }

        Value = value;
    }

    public decimal Value { get; }

    /// <summary>Değişmez kültürde kuruşsuz tutar: <c>450000</c>.</summary>
    public override string ToString() => Value.ToString("0", Invariant);

    /// <summary>tr-TR kuruşsuz tutar metnini ayrıştırır; baştaki/sondaki boşluk kırpılır.</summary>
    public static bool TryParse(string? text, out TargetAmount amount, out TargetAmountError? error)
    {
        amount = default;
        var trimmed = text?.Trim() ?? string.Empty;
        var match = trimmed.Length is > 0 and <= MaxInputLength ? WholeLira().Match(trimmed) : null;
        if (match is not { Success: true } || match.Groups["sign"].Success)
        {
            error = TargetAmountError.Invalid;
            return false;
        }

        var digits = match
            .Groups["integer"]
            .Value.Replace(".", string.Empty, StringComparison.Ordinal)
            .TrimStart('0');

        // 13+ hane üst sınırın üstündedir; decimal taşmasına varmadan reddedilir.
        if (digits.Length > 12)
        {
            error = TargetAmountError.TooLarge;
            return false;
        }

        var value = digits.Length == 0 ? 0m : decimal.Parse(digits, NumberStyles.None, Invariant);
        error = Validate(value);
        if (error is not null)
        {
            return false;
        }

        amount = new TargetAmount(value);
        return true;
    }

    /// <summary>Sayısal kurallar: tam sayı, 0'dan büyük, en çok <see cref="Max"/>.</summary>
    public static TargetAmountError? Validate(decimal value)
    {
        if (value <= 0m || decimal.Truncate(value) != value)
        {
            return TargetAmountError.Invalid;
        }

        return value > Max ? TargetAmountError.TooLarge : null;
    }

    // Ayraçsız rakamlar ya da 1–3 rakam + noktalı üçlü gruplar; ondalık kısım yok. Yalnız ASCII rakam.
    [GeneratedRegex(
        @"^(?<sign>-)?(?<integer>[0-9]+|[0-9]{1,3}(?:\.[0-9]{3})+)$",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 100
    )]
    private static partial Regex WholeLira();
}
