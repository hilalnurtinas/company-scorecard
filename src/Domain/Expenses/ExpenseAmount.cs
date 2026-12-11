using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.Domain.Expenses;

/// <summary>Gider tutarının neden kabul edilmediği (alan mesajı seçimi için; değer içermez).</summary>
public enum ExpenseAmountError
{
    /// <summary>Boş, sayı değil, 0, negatif ya da ikiden çok ondalık.</summary>
    Invalid = 1,

    /// <summary>Üst sınırı aşıyor.</summary>
    TooLarge,
}

/// <summary>
/// Gider tutarı (spec 0019 Req 4): KDV hariç, kuruşuyla saklanır (<c>numeric(18,2)</c>); 0'dan büyük, en çok
/// ₺999.999.999.999,99, en çok 2 ondalık. Girdi tr-TR biçimidir (<c>12.500,50</c>, <c>12500,5</c>); kural ve
/// ayrıştırma teklif tutarıyla aynıdır (<see cref="QuoteAmount"/>, spec 0006 Req 3).
/// </summary>
public static class ExpenseAmount
{
    public static readonly decimal Max = QuoteAmount.Max;

    public static bool TryParse(string? text, out decimal value, out ExpenseAmountError? error)
    {
        if (QuoteAmount.TryParse(text, out var amount, out var quoteError))
        {
            value = amount.Value;
            error = null;
            return true;
        }

        value = 0m;
        error =
            quoteError == QuoteAmountError.TooLarge
                ? ExpenseAmountError.TooLarge
                : ExpenseAmountError.Invalid;
        return false;
    }

    /// <summary>Sayısal kural (ayrıştırılmış değer için): 0'dan büyük, üst sınır, en çok 2 ondalık.</summary>
    public static bool IsValid(decimal value) => QuoteAmount.Validate(value) is null;

    /// <summary>Kuruşsuz gösterim: <see cref="MidpointRounding.AwayFromZero"/> (BR-15).</summary>
    public static decimal Whole(decimal value) =>
        Math.Round(value, 0, MidpointRounding.AwayFromZero);
}
