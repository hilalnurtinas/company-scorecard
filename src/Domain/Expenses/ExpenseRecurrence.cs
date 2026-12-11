using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Expenses;

/// <summary>
/// Aylık tekrar kuralı (spec 0019 Req 6, 8; BR-13): kategori, tutar, açıklama, ayın günü, başlangıç ve isteğe
/// bağlı bitiş ayı. Kuralın her ayı için öneri <see cref="ExpenseSchedule"/> ile hesaplanır, saklanmaz. Kural
/// değişikliği yalnız henüz onaylanmamış önerilere uygulanır (onaylanmış gider kendi değerlerini taşır). Kural
/// silinmez, bitirilir. İyimser kilit <see cref="Version"/> (<c>xmin</c>).
/// </summary>
public sealed class ExpenseRecurrence : ITenantOwned
{
    private ExpenseRecurrence() { }

    public Guid Id { get; private init; }

    public Guid OrganizationId { get; private init; }

    public Guid CategoryId { get; private set; }

    public decimal Amount { get; private set; }

    public string? Description { get; private set; }

    /// <summary>İlk giderin günü (1–31); kısa ayda ayın son günü kullanılır.</summary>
    public int DayOfMonth { get; private init; }

    public Period StartPeriod { get; private init; }

    public Period? EndPeriod { get; private set; }

    public DateTimeOffset CreatedAt { get; private init; }

    public uint Version { get; private set; }

    /// <summary>İlk giderden kural: gün ve başlangıç ayı ilk giderin tarihinden gelir.</summary>
    public static ExpenseRecurrence Create(
        Guid organizationId,
        DateOnly firstDate,
        Guid categoryId,
        decimal amount,
        string? description,
        Period? endPeriod,
        DateTimeOffset now
    )
    {
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("Kurum kimliği boş olamaz.", nameof(organizationId));
        }

        var start = Period.FromDate(firstDate);
        EnsureValues(categoryId, amount, start, endPeriod);
        return new ExpenseRecurrence
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = organizationId,
            CategoryId = categoryId,
            Amount = amount,
            Description = ExpenseDescription.Normalize(description),
            DayOfMonth = firstDate.Day,
            StartPeriod = start,
            EndPeriod = endPeriod,
            CreatedAt = now,
        };
    }

    /// <summary>Tekrarı düzenle (Req 8). Hiçbir alan değişmediyse <c>false</c>.</summary>
    public bool Update(Guid categoryId, decimal amount, string? description, Period? endPeriod)
    {
        EnsureValues(categoryId, amount, StartPeriod, endPeriod);
        var normalized = ExpenseDescription.Normalize(description);
        if (
            categoryId == CategoryId
            && amount == Amount
            && normalized == Description
            && endPeriod == EndPeriod
        )
        {
            return false;
        }

        CategoryId = categoryId;
        Amount = amount;
        Description = normalized;
        EndPeriod = endPeriod;
        return true;
    }

    /// <summary>Tekrarı bitir (Req 8): <paramref name="lastPeriod"/> son aydır.</summary>
    public bool End(Period lastPeriod)
    {
        if (lastPeriod < StartPeriod)
        {
            throw new ArgumentOutOfRangeException(
                nameof(lastPeriod),
                "Bitiş ayı başlangıçtan önce olamaz."
            );
        }

        if (EndPeriod == lastPeriod)
        {
            return false;
        }

        EndPeriod = lastPeriod;
        return true;
    }

    /// <summary>Kural bu ayda tekrar eder mi (başlangıç ≤ ay ≤ bitiş).</summary>
    public bool IsActiveIn(Period period) =>
        period >= StartPeriod && (EndPeriod is not { } end || period <= end);

    /// <summary>Ayın günü; ay kısaysa ayın son günü (31 Ocak → 28/29 Şubat, 31 Mart).</summary>
    public DateOnly DateIn(Period period) =>
        new(
            period.Year,
            period.Month,
            Math.Min(DayOfMonth, DateTime.DaysInMonth(period.Year, period.Month))
        );

    private static void EnsureValues(Guid categoryId, decimal amount, Period start, Period? end)
    {
        if (categoryId == Guid.Empty)
        {
            throw new ArgumentException("Kategori boş olamaz.", nameof(categoryId));
        }

        if (!ExpenseAmount.IsValid(amount))
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Gider tutarı geçersiz.");
        }

        if (end is { } e && e < start)
        {
            throw new ArgumentOutOfRangeException(
                nameof(end),
                "Bitiş ayı başlangıçtan önce olamaz."
            );
        }
    }
}
