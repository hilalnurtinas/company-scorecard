using CompanyScorecard.Domain.Customers;

namespace CompanyScorecard.Application.Common.Persistence;

/// <summary>
/// Kiracı filtresine tabi müşteri erişimi: yalnız oturumdaki kurumun kartları görünür ve değişir.
/// Yazma metotları kaydeder; aynı unvan <c>DuplicateCustomerTitleException</c>, sürüm uyuşmazlığı
/// <c>CustomerConcurrencyConflictException</c> olarak döner.
/// </summary>
public interface ICustomerRepository
{
    public const int PageSize = 50;

    /// <summary>Okuma için (izlenmez).</summary>
    Task<Customer?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Düzenleme için (izlenir; <see cref="UpdateAsync"/> ile kaydedilir).</summary>
    Task<Customer?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken);

    Task<CustomerTitleMatch?> FindByTitleKeyAsync(
        string titleKey,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Unvana göre Türkçe alfabe sırası, sayfa başına <see cref="PageSize"/> kart.
    /// <paramref name="foldedSearch"/> <c>CustomerText.Fold</c> ile katlanmış arama metnidir.
    /// </summary>
    Task<CustomerPageResult> ListAsync(
        string? foldedSearch,
        int page,
        CancellationToken cancellationToken
    );

    Task AddAsync(Customer customer, CancellationToken cancellationToken);

    /// <summary>Kurumun bütün unvan anahtarları (<c>CustomerText.TitleKey</c>; spec 0021 Req 7).</summary>
    Task<IReadOnlySet<string>> ListTitleKeysAsync(CancellationToken cancellationToken);

    /// <summary>Kurumun unvan anahtarları → kart kimliği ve unvanı (spec 0022 Req 4: teklif satırındaki müşteri eşleme).</summary>
    Task<IReadOnlyDictionary<string, CustomerTitleMatch>> ListTitleIndexAsync(
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Kartları tek <c>SaveChanges</c>'te ekler (spec 0021 Req 9; açık zincir transaction'ına katılır). Unvan
    /// dizini çakışırsa hiçbir kart yazılmaz, eklenenler izlemeden çıkarılır ve <c>CustomerTitleTakenException</c>.
    /// </summary>
    Task AddRangeAsync(IReadOnlyList<Customer> customers, CancellationToken cancellationToken);

    /// <summary>
    /// Kartı, kullanıcının açtığı <paramref name="expectedVersion"/> sürümüne karşı kaydeder; arada
    /// başkası kaydetmişse hiçbir şey yazılmaz.
    /// </summary>
    Task UpdateAsync(Customer customer, uint expectedVersion, CancellationToken cancellationToken);
}

public sealed record CustomerTitleMatch(Guid Id, string Title);

public sealed record CustomerPageResult(IReadOnlyList<Customer> Items, int Total);
