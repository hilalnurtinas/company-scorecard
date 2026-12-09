using System.Globalization;
using System.Text.RegularExpressions;

namespace CompanyScorecard.Domain.Quotes;

/// <summary>Tutarın neden kabul edilmediği (alan mesajı seçimi için; değer içermez).</summary>
public enum QuoteAmountError
{
    Empty = 1,
    Format,
    TooManyDecimals,
    NotPositive,
    TooLarge,
}

/// <summary>
/// Teklif tutarı (spec 0006, Req 1 ve 3): KDV hariç, kuruşuyla saklanan <c>decimal</c>
/// (<c>numeric(18,2)</c>); 0'dan büyük, en çok <see cref="Max"/>, en çok 2 ondalık. Girdi yalnız tr-TR
/// biçimidir (<c>1.250.000,50</c>, <c>1250000,5</c>, <c>1250000</c>); başka biçim reddedilir. Kuruşsuz
/// gösterim <see cref="MidpointRounding.AwayFromZero"/> ile yuvarlanır (docs/conventions.md).
/// </summary>
public readonly partial record struct QuoteAmount
{
    public const int MaxDecimals = 2;

    /// <summary>Girdi metninin üst sınırı (ayrıştırma maliyetini sınırlar).</summary>
    public const int MaxInputLength = 40;

    public static readonly decimal Max = 999_999_999_999.99m;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public QuoteAmount(decimal value)
    {
        if (Validate(value) is { } error)
        {
            throw new ArgumentOutOfRangeException(nameof(value), Describe(error));
        }

        Value = value;
    }

    public decimal Value { get; }

    /// <summary>Kuruşsuz tutar: yarım kuruş yukarı (<c>,50</c> → yukarı, <c>,49</c> → aşağı).</summary>
    public decimal Whole => Math.Round(Value, 0, MidpointRounding.AwayFromZero);

    /// <summary>Değişmez kültürde tam tutar, her zaman iki ondalık: <c>1250000.50</c>.</summary>
    public string ToInvariantString() => Value.ToString("0.00", Invariant);

    /// <summary>Değişmez kültürde kuruşsuz tutar: <c>1250001</c>.</summary>
    public string WholeToInvariantString() => Whole.ToString("0", Invariant);

    public override string ToString() => ToInvariantString();

    public static QuoteAmount Parse(string? text) =>
        TryParse(text, out var amount, out var error)
            ? amount
            : throw new FormatException(Describe(error!.Value));

    /// <summary>
    /// tr-TR tutar metnini ayrıştırır: binlik ayraç nokta (üçlü gruplar) ya da hiç; ondalık ayraç
    /// virgül. Baştaki/sondaki boşluk kırpılır; eksi işareti tanınır ama "0'dan büyük" kuralına takılır.
    /// </summary>
    public static bool TryParse(string? text, out QuoteAmount amount, out QuoteAmountError? error)
    {
        amount = default;
        var trimmed = text?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            error = QuoteAmountError.Empty;
            return false;
        }

        var match = trimmed.Length <= MaxInputLength ? TurkishAmount().Match(trimmed) : null;
        if (match is not { Success: true })
        {
            error = QuoteAmountError.Format;
            return false;
        }

        var integerDigits = match
            .Groups["integer"]
            .Value.Replace(".", string.Empty, StringComparison.Ordinal)
            .TrimStart('0');
        var fraction = match.Groups["fraction"].Value;
        if (fraction.Length > MaxDecimals)
        {
            error = QuoteAmountError.TooManyDecimals;
            return false;
        }

        // 13+ hane her durumda üst sınırın üstündedir; decimal taşmasına varmadan reddedilir.
        if (integerDigits.Length > 12)
        {
            error = match.Groups["sign"].Success
                ? QuoteAmountError.NotPositive
                : QuoteAmountError.TooLarge;
            return false;
        }

        var value = decimal.Parse(
            (integerDigits.Length == 0 ? "0" : integerDigits)
                + (fraction.Length == 0 ? string.Empty : "." + fraction),
            NumberStyles.AllowDecimalPoint,
            Invariant
        );
        if (match.Groups["sign"].Success)
        {
            value = -value;
        }

        error = Validate(value);
        if (error is not null)
        {
            return false;
        }

        amount = new QuoteAmount(value);
        return true;
    }

    /// <summary>Sayısal kurallar: 0'dan büyük, en çok <see cref="Max"/>, en çok 2 ondalık.</summary>
    public static QuoteAmountError? Validate(decimal value)
    {
        if (value <= 0m)
        {
            return QuoteAmountError.NotPositive;
        }

        if (value > Max)
        {
            return QuoteAmountError.TooLarge;
        }

        return decimal.Round(value, MaxDecimals) != value ? QuoteAmountError.TooManyDecimals : null;
    }

    private static string Describe(QuoteAmountError error) =>
        error switch
        {
            QuoteAmountError.Empty => "Tutar boş.",
            QuoteAmountError.Format => "Tutar tr-TR biçiminde değil.",
            QuoteAmountError.TooManyDecimals => "Tutar en çok 2 ondalık içerebilir.",
            QuoteAmountError.NotPositive => "Tutar 0'dan büyük olmalı.",
            QuoteAmountError.TooLarge => "Tutar üst sınırı aşıyor.",
            _ => "Tutar geçersiz.",
        };

    // Tam sayı kısmı ya ayraçsız rakamlar ya da 1–3 rakam + noktalı üçlü gruplar; ondalık virgülle.
    // Yalnız ASCII rakam ([0-9]; \d Unicode rakamlarını da kabul ederdi).
    [GeneratedRegex(
        @"^(?<sign>-)?(?<integer>[0-9]+|[0-9]{1,3}(?:\.[0-9]{3})+)(?:,(?<fraction>[0-9]+))?$",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 100
    )]
    private static partial Regex TurkishAmount();
}
