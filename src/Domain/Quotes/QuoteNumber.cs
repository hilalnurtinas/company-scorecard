using System.Globalization;

namespace CompanyScorecard.Domain.Quotes;

/// <summary>
/// Görünen teklif numarası <c>TKF-YYYY-NNN</c> (BR-16, spec 0006 Req 2): YYYY oluşturma anının kurum
/// takvimindeki yılı, NNN kurum ve yıl başına 001'den boşluksuz artan sıra; en az üç hane (999'dan sonra
/// 1000). Numara yalnız gösterim ve arama içindir; kimlik <c>Guid</c>'dir.
/// </summary>
public readonly record struct QuoteNumber
{
    public const string Prefix = "TKF";
    public const int MaxLength = 20;

    public QuoteNumber(int year, int sequence)
    {
        if (year is < 1 or > 9999)
        {
            throw new ArgumentOutOfRangeException(nameof(year), year, "Yıl 1–9999 olmalı.");
        }

        if (sequence < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(sequence), sequence, "Sıra 1'den başlar.");
        }

        Year = year;
        Sequence = sequence;
    }

    public int Year { get; }

    public int Sequence { get; }

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Prefix}-{Year:D4}-{Sequence:D3}");
}
