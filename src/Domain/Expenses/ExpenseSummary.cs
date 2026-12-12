namespace CompanyScorecard.Domain.Expenses;

/// <summary>Kategori payı: kuruşlu toplam ve ay toplamındaki aşağı yuvarlanmış yüzde.</summary>
public sealed record ExpenseCategoryTotal(Guid CategoryId, decimal Amount, int SharePercent);

/// <summary>
/// Ay toplamı ve kategoriye göre özet (spec 0019 Req 3; hassas alan 2, 7) — saf hesap, saklanmaz (değişmez 4).
/// Toplamlar kuruşlu tutarlar üzerinden; pay <c>floor(100 × kategori / toplam)</c>; tutara göre büyükten
/// küçüğe (eşitlikte ilk görünen önce). Gideri olmayan kategori yer almaz. Önyüz bunları yeniden hesaplamaz
/// (yasak 7).
/// </summary>
public sealed record ExpenseSummary(decimal Total, IReadOnlyList<ExpenseCategoryTotal> ByCategory)
{
    public static ExpenseSummary Of(IEnumerable<(Guid CategoryId, decimal Amount)> expenses)
    {
        ArgumentNullException.ThrowIfNull(expenses);
        var groups = expenses
            .GroupBy(e => e.CategoryId)
            .Select(g => (CategoryId: g.Key, Amount: g.Sum(e => e.Amount)))
            .ToList();
        var total = groups.Sum(g => g.Amount);
        var byCategory = groups
            .OrderByDescending(g => g.Amount)
            .Select(g => new ExpenseCategoryTotal(
                g.CategoryId,
                g.Amount,
                total == 0m ? 0 : (int)Math.Floor(g.Amount * 100m / total)
            ))
            .ToList();
        return new ExpenseSummary(total, byCategory);
    }
}
