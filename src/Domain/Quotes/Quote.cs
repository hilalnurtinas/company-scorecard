using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Customers;

namespace CompanyScorecard.Domain.Quotes;

/// <summary>
/// Teklif (spec 0006). Oluşturulduğu anda TASLAK, R0 ve <c>TKF-YYYY-NNN</c> numarasını alır; numara ve
/// sürüm sonradan değişmez (Req 2). TASLAK'ta düzenleme R0'ın kendisini değiştirir (Req 4). Teklif
/// silinmez (Req 5). Müşteri ve sorumlunun kurumdan olduğu Application kurallarında denetlenir.
/// </summary>
public sealed class Quote : ITenantOwned
{
    private readonly List<QuoteRevision> _revisions = [];

    private Quote() { }

    public Guid Id { get; private set; }

    public Guid OrganizationId { get; private set; }

    /// <summary>Numaranın yılı: oluşturma anının kurum takvimindeki yılı (teklif tarihinin değil).</summary>
    public int Year { get; private set; }

    public int Sequence { get; private set; }

    /// <summary>Görünen numara (<see cref="QuoteNumber"/>); saklanır, değişmez.</summary>
    public string Number { get; private set; } = string.Empty;

    public QuoteStatus Status { get; private set; }

    public Guid CustomerId { get; private set; }

    public Guid AssigneeUserId { get; private set; }

    /// <summary>Arama anahtarı: katlanmış numara + konu (<see cref="CustomerText.Fold"/>).</summary>
    public string SearchKey { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Son değişiklik anı; liste bu alana göre sıralanır (Req 7).</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>İyimser kilit sürümü (PostgreSQL <c>xmin</c>); veritabanı üretir.</summary>
    public uint Version { get; private set; }

    public IReadOnlyList<QuoteRevision> Revisions => _revisions;

    /// <summary>Geçerli sürüm: en yüksek sürüm numaralı (v1'de yalnız R0).</summary>
    public QuoteRevision CurrentRevision => _revisions.MaxBy(r => r.RevisionNo)!;

    public static Quote Create(
        Guid organizationId,
        QuoteNumber number,
        Guid customerId,
        Guid assigneeUserId,
        QuoteContent content,
        DateTimeOffset now
    )
    {
        if (organizationId == Guid.Empty)
        {
            throw new ArgumentException("Kurum kimliği boş olamaz.", nameof(organizationId));
        }

        if (number.Year != OrganizationClock.Year(now))
        {
            throw new ArgumentException(
                "Numaranın yılı oluşturma anının yılı olmalı.",
                nameof(number)
            );
        }

        var quote = new Quote
        {
            Id = Guid.CreateVersion7(now),
            OrganizationId = organizationId,
            Year = number.Year,
            Sequence = number.Sequence,
            Number = number.ToString(),
            Status = QuoteStatus.Draft,
            CreatedAt = now,
        };
        quote._revisions.Add(
            QuoteRevision.CreateInitial(
                organizationId,
                quote.Id,
                content,
                OrganizationClock.Today(now),
                now
            )
        );
        quote.Apply(customerId, assigneeUserId, now);
        return quote;
    }

    /// <summary>
    /// TASLAK teklifin numara ve sürüm dışındaki tüm alanlarını değiştirir (Req 4): R0 yerinde
    /// düzenlenir. TASLAK dışı teklif bu yolla değişmez.
    /// </summary>
    public void UpdateDraft(
        Guid customerId,
        Guid assigneeUserId,
        QuoteContent content,
        DateTimeOffset now
    )
    {
        if (Status != QuoteStatus.Draft)
        {
            throw new InvalidOperationException("Yalnız TASLAK teklif düzenlenebilir.");
        }

        CurrentRevision.Apply(content, OrganizationClock.Today(now));
        Apply(customerId, assigneeUserId, now);
    }

    private void Apply(Guid customerId, Guid assigneeUserId, DateTimeOffset now)
    {
        if (customerId == Guid.Empty)
        {
            throw new ArgumentException("Müşteri zorunludur.", nameof(customerId));
        }

        if (assigneeUserId == Guid.Empty)
        {
            throw new ArgumentException("Sorumlu zorunludur.", nameof(assigneeUserId));
        }

        CustomerId = customerId;
        AssigneeUserId = assigneeUserId;
        SearchKey = string.Join(
            '\n',
            CustomerText.Fold(Number),
            CustomerText.Fold(CurrentRevision.Subject)
        );
        UpdatedAt = now;
    }
}
