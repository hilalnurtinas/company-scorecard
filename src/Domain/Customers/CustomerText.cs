using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CompanyScorecard.Domain.Customers;

/// <summary>
/// Müşteri kartı metin kuralları (spec 0005, Req 2, 3, 9): boşluk düzeltmesi, unvan benzersizlik
/// anahtarı, arama anahtarı, etiket tekilleştirme ve alan biçimleri.
/// </summary>
public static partial class CustomerText
{
    /// <summary>
    /// Türkçe kültür yalnız kullanıcı metninden türetilen benzersizlik ve arama anahtarları içindir
    /// (Req 3: <c>İ</c>↔<c>i</c>, <c>I</c>↔<c>ı</c>). Kod, enum ve teknik anahtar karşılaştırması
    /// değildir; onlar <c>Ordinal</c> kalır (docs/conventions.md, Known traps).
    /// </summary>
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    private const string PhoneAllowedCharacters = "0123456789 +()-";

    /// <summary>Kırpar, içteki ardışık boşlukları teke indirir ve NFC'ye çevirir. <c>null</c> → "".</summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);
        var pendingSpace = false;
        foreach (var character in value.Normalize(NormalizationForm.FormC))
        {
            if (char.IsWhiteSpace(character))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }

    /// <summary>İsteğe bağlı alan: kırpma sonrası boş kalırsa "girilmemiş" (<c>null</c>).</summary>
    public static string? NormalizeOptional(string? value)
    {
        var normalized = Normalize(value);
        return normalized.Length == 0 ? null : normalized;
    }

    /// <summary>
    /// Unvanın kurum içi benzersizlik anahtarı: düzeltilmiş unvanın Türkçe küçük harfi. Noktalama
    /// korunur ("Ltd." ≠ "Ltd").
    /// </summary>
    public static string TitleKey(string title) => Normalize(title).ToLower(Turkish);

    /// <summary>
    /// Arama katlaması (Req 9): Türkçe küçük harf, sonra <c>ı→i, ş→s, ç→c, ğ→g, ö→o, ü→u</c> (ve
    /// şapkalı <c>â, î, û</c>). Hem saklanan anahtara hem arama metnine aynı uygulanır.
    /// </summary>
    public static string Fold(string? text)
    {
        var lower = Normalize(text).ToLower(Turkish);
        var builder = new StringBuilder(lower.Length);
        foreach (var character in lower)
        {
            builder.Append(
                character switch
                {
                    'ı' or 'î' => 'i',
                    'ş' => 's',
                    'ç' => 'c',
                    'ğ' => 'g',
                    'ö' => 'o',
                    'ü' or 'û' => 'u',
                    'â' => 'a',
                    _ => character,
                }
            );
        }

        return builder.ToString();
    }

    /// <summary>Unvan + yetkili + etiketlerin katlanmış birleşimi (satır sonuyla ayrılır).</summary>
    public static string SearchKey(string title, string? contactName, IEnumerable<string> tags) =>
        string.Join('\n', new[] { title, contactName ?? string.Empty }.Concat(tags).Select(Fold));

    /// <summary>
    /// Etiketleri düzeltir; boş kalanları atar; Türkçe büyük/küçük harf farkıyla aynı olanları teke
    /// indirir (ilk yazılış korunur), sırayı korur.
    /// </summary>
    public static string[] NormalizeTags(IEnumerable<string?>? tags)
    {
        if (tags is null)
        {
            return [];
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<string>();
        foreach (var tag in tags)
        {
            var normalized = Normalize(tag);
            if (normalized.Length > 0 && seen.Add(normalized.ToLower(Turkish)))
            {
                result.Add(normalized);
            }
        }

        return [.. result];
    }

    /// <summary><c>ad@alan.uzantı</c> biçimi: boşluksuz, tek <c>@</c>, alan adında en az bir nokta.</summary>
    public static bool IsValidEmail(string email) =>
        email.Length <= Customer.EmailMaxLength && EmailPattern().IsMatch(email);

    /// <summary>Yalnız rakam, boşluk, <c>+ ( ) -</c>; en az 7 rakam; en çok 30 karakter.</summary>
    public static bool IsValidPhone(string phone) =>
        phone.Length <= Customer.PhoneMaxLength
        && phone.All(c => PhoneAllowedCharacters.Contains(c, StringComparison.Ordinal))
        && phone.Count(char.IsAsciiDigit) >= Customer.PhoneMinDigits;

    [GeneratedRegex(
        @"^[^@\s]+@[^@\s.]+(\.[^@\s.]+)+$",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 100
    )]
    private static partial Regex EmailPattern();
}
