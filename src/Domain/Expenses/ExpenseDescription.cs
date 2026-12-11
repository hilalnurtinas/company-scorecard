namespace CompanyScorecard.Domain.Expenses;

/// <summary>
/// Gider açıklaması (spec 0019 Req 4): isteğe bağlı, en çok <see cref="MaxLength"/> karakter; boş ya da yalnız
/// boşluk "yok" sayılır. Kişisel veri içerebilir (KVKK): olay kaydına ve loglara yazılmaz (Req 10).
/// </summary>
public static class ExpenseDescription
{
    public const int MaxLength = 200;

    /// <summary>Kırpılmış açıklama; boşsa <c>null</c>. Sınırı aşan metin geçersizdir.</summary>
    public static bool TryNormalize(string? text, out string? description)
    {
        var trimmed = text?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            description = null;
            return true;
        }

        description = trimmed;
        return trimmed.Length <= MaxLength;
    }

    public static string? Normalize(string? text) =>
        TryNormalize(text, out var description)
            ? description
            : throw new ArgumentException("Açıklama en çok 200 karakter olabilir.", nameof(text));
}
