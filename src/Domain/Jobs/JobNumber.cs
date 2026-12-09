using System.Globalization;
using System.Text;

namespace CompanyScorecard.Domain.Jobs;

/// <summary>
/// Görünen iş numarası <c>İŞ-NNN</c> (BR-16, spec 0011 Req 9): kurum başına 001'den boşluksuz artan
/// sıra, yılsız; en az üç hane (999'dan sonra <c>İŞ-1000</c>). Türkçe karakter içerir: metin NFC
/// normalizedir; numara yalnız gösterim ve arama içindir — DB anahtarı ve URL <c>Guid</c>'dir (Known
/// traps).
/// </summary>
public readonly record struct JobNumber
{
    /// <summary><c>İŞ</c> (U+0130, U+015E), NFC.</summary>
    public static readonly string Prefix = "İŞ".Normalize(NormalizationForm.FormC);

    public const int MaxLength = 20;

    public JobNumber(int sequence)
    {
        if (sequence < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(sequence), sequence, "Sıra 1'den başlar.");
        }

        Sequence = sequence;
    }

    public int Sequence { get; }

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Prefix}-{Sequence:D3}")
            .Normalize(NormalizationForm.FormC);
}
