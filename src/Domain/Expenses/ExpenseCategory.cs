using CompanyScorecard.Domain.Common;

namespace CompanyScorecard.Domain.Expenses;

/// <summary>
/// Kurum tanımlı gider kategorisi (spec 0019 Req 5). Giderler ve tekrar kuralları kategoriye kimlikle bağlıdır:
/// yeniden adlandırma geçmiş giderlerde de görünür. Gideri ya da kuralı olan kategori silinemez (veritabanında
/// RESTRICT). Her kurum dört <see cref="Defaults"/> kategoriyle başlar (migration ve kurum ekleme tetikleyicisi;
/// plan R3).
/// </summary>
public sealed class ExpenseCategory : ITenantOwned
{
    /// <summary>Varsayılan kategoriler, bu sırayla (alan dokümanı mockup'ı).</summary>
    public static readonly IReadOnlyList<string> Defaults =
    [
        "Personel",
        "Taşeron / dış hizmet",
        "Ofis ve operasyon",
        "Pazarlama",
    ];

    private ExpenseCategory() { }

    public Guid Id { get; private init; }

    public Guid OrganizationId { get; private init; }

    public string Name { get; private set; } = string.Empty;

    /// <summary>Benzersizlik anahtarı (<see cref="ExpenseCategoryName.Normalized"/>).</summary>
    public string NormalizedName { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private init; }

    public static ExpenseCategory Create(
        Guid organizationId,
        ExpenseCategoryName name,
        DateTimeOffset now
    )
    {
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("Kurum kimliği boş olamaz.", nameof(organizationId));
        }

        EnsureName(name);
        return new ExpenseCategory
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = organizationId,
            Name = name.Value,
            NormalizedName = name.Normalized,
            CreatedAt = now,
        };
    }

    public void Rename(ExpenseCategoryName name)
    {
        EnsureName(name);
        Name = name.Value;
        NormalizedName = name.Normalized;
    }

    private static void EnsureName(ExpenseCategoryName name)
    {
        if (string.IsNullOrEmpty(name.Value))
        {
            throw new ArgumentException("Kategori adı boş olamaz.", nameof(name));
        }
    }
}
