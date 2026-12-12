using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Expenses;

/// <summary>
/// Gider (spec 0019 Req 4): tarih, kategori, kuruşlu tutar, isteğe bağlı açıklama; ayı (<see cref="Period"/>)
/// tarihten gelir. Tekrarlı bir kuraldan geldiyse <see cref="RecurrenceId"/> taşır: aynı kural ve ay için tek
/// gider olur (benzersiz indeks; plan R2). Salt ekleme değildir: değiştirilir ve silinir, izi olay kaydındadır.
/// Toplamlar burada tutulmaz (<see cref="ExpenseSummary"/>, değişmez 4). İyimser kilit <see cref="Version"/>
/// (<c>xmin</c>).
/// </summary>
public sealed class Expense : ITenantOwned
{
    private Expense() { }

    public Guid Id { get; private init; }

    public Guid OrganizationId { get; private init; }

    public DateOnly Date { get; private set; }

    public Period Period { get; private set; }

    public Guid CategoryId { get; private set; }

    public decimal Amount { get; private set; }

    public string? Description { get; private set; }

    public Guid? RecurrenceId { get; private init; }

    public DateTimeOffset CreatedAt { get; private init; }

    public uint Version { get; private set; }

    public static Expense Create(
        Guid organizationId,
        DateOnly date,
        Guid categoryId,
        decimal amount,
        string? description,
        Guid? recurrenceId,
        DateTimeOffset now
    )
    {
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("Kurum kimliği boş olamaz.", nameof(organizationId));
        }

        Ensure(categoryId, amount);
        return new Expense
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = organizationId,
            Date = date,
            Period = Period.FromDate(date),
            CategoryId = categoryId,
            Amount = amount,
            Description = ExpenseDescription.Normalize(description),
            RecurrenceId = recurrenceId,
            CreatedAt = now,
        };
    }

    /// <summary>
    /// Alanları değiştirir; önceki tarih ve tutarı döndürür (olay kaydı için). Hiçbir alan değişmediyse
    /// <c>null</c> döner ve gider değişmez.
    /// </summary>
    public ExpenseChange? Change(
        DateOnly date,
        Guid categoryId,
        decimal amount,
        string? description
    )
    {
        Ensure(categoryId, amount);
        var normalized = ExpenseDescription.Normalize(description);
        if (
            date == Date
            && categoryId == CategoryId
            && amount == Amount
            && normalized == Description
        )
        {
            return null;
        }

        var change = new ExpenseChange(Date, Amount, CategoryId);
        Date = date;
        Period = Period.FromDate(date);
        CategoryId = categoryId;
        Amount = amount;
        Description = normalized;
        return change;
    }

    /// <summary>Geçmiş ay (BR-12): giderin ayı <paramref name="today"/>'in ayından önce.</summary>
    public bool IsPastPeriod(DateOnly today) => Period < Period.FromDate(today);

    private static void Ensure(Guid categoryId, decimal amount)
    {
        if (categoryId == Guid.Empty)
        {
            throw new ArgumentException("Kategori boş olamaz.", nameof(categoryId));
        }

        if (!ExpenseAmount.IsValid(amount))
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Gider tutarı geçersiz.");
        }
    }
}

/// <summary>Değişiklikten önceki değerler (olay kaydının "eski" alanları).</summary>
public sealed record ExpenseChange(
    DateOnly PreviousDate,
    decimal PreviousAmount,
    Guid PreviousCategoryId
);
