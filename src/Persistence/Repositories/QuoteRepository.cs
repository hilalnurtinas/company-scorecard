using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Persistence.Configurations;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>
/// Teklifler; her sorgu (sayaç artırması dahil) kiracı filtresinden geçer — filtre atlanmaz, ham SQL
/// yok. Numara: sayaç satırı <c>ExecuteUpdate</c> ile atomik artırılır (satır kilidi eşzamanlıları
/// sıraya koyar) ve teklif aynı transaction'da eklenir (spec 0006, plan R1). Arama katlanmış
/// <c>search_key</c>'lerde kaçışlı <c>LIKE</c>.
/// </summary>
internal sealed class QuoteRepository(ScorecardDbContext dbContext) : IQuoteRepository
{
    private const string LikeEscape = "\\";

    public Task<QuoteView?> GetViewAsync(Guid id, CancellationToken cancellationToken) =>
        Rows().Where(r => r.Id == id).Select(ToView).SingleOrDefaultAsync(cancellationToken);

    public Task<Quote?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext
            .Quotes.Include(q => q.Revisions)
            .SingleOrDefaultAsync(q => q.Id == id, cancellationToken);

    public Task<Quote?> GetWithRevisionsAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext
            .Quotes.AsNoTracking()
            .Include(q => q.Revisions)
            .SingleOrDefaultAsync(q => q.Id == id, cancellationToken);

    public async Task<QuotePageResult> ListAsync(
        string? foldedSearch,
        Guid? customerId,
        IReadOnlyCollection<QuoteStatus>? statuses,
        int page,
        CancellationToken cancellationToken
    )
    {
        var query = Rows();
        if (customerId is { } customer)
        {
            query = query.Where(r => r.CustomerId == customer);
        }

        if (statuses is not null)
        {
            var selected = statuses.ToArray();
            query = query.Where(r => selected.Contains(r.Status));
        }

        if (!string.IsNullOrEmpty(foldedSearch))
        {
            var pattern = "%" + EscapeLike(foldedSearch) + "%";
            query = query.Where(r =>
                EF.Functions.Like(r.SearchKey, pattern, LikeEscape)
                || EF.Functions.Like(r.CustomerSearchKey, pattern, LikeEscape)
            );
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(r => r.UpdatedAt)
            .ThenByDescending(r => r.Year)
            .ThenByDescending(r => r.Sequence)
            .Skip((page - 1) * IQuoteRepository.PageSize)
            .Take(IQuoteRepository.PageSize)
            .Select(ToView)
            .ToListAsync(cancellationToken);
        return new QuotePageResult(items, total);
    }

    public async Task<IReadOnlyList<OpenQuote>> ListOpenAsync(
        Guid? customerId,
        CancellationToken cancellationToken
    )
    {
        var open = QuoteStatuses.Open;
        var query = Rows().Where(r => open.Contains(r.Status) && r.FirstSentDate != null);
        if (customerId is { } customer)
        {
            query = query.Where(r => r.CustomerId == customer);
        }

        return await query
            .Select(r => new OpenQuote(r.Amount, r.FirstSentDate!.Value))
            .ToListAsync(cancellationToken);
    }

    public async Task<QuoteRevisionsView?> ListRevisionsAsync(
        Guid quoteId,
        CancellationToken cancellationToken
    )
    {
        var status = await dbContext
            .Quotes.AsNoTracking()
            .Where(q => q.Id == quoteId)
            .Select(q => (QuoteStatus?)q.Status)
            .SingleOrDefaultAsync(cancellationToken);
        if (status is not { } quoteStatus)
        {
            return null;
        }

        var revisions = await dbContext
            .QuoteRevisions.AsNoTracking()
            .Where(r => r.QuoteId == quoteId)
            .OrderBy(r => r.RevisionNo)
            .Select(r => new QuoteRevisionView(
                r.RevisionNo,
                r.Subject,
                r.Amount,
                r.QuoteDate,
                r.ValidUntil,
                r.Note,
                r.SentDate
            ))
            .ToListAsync(cancellationToken);
        return new QuoteRevisionsView(quoteStatus, revisions);
    }

    public async Task<IReadOnlyList<CustomerDecisionView>> ListDecisionsAsync(
        Guid quoteId,
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .CustomerDecisions.AsNoTracking()
            .Where(d => d.QuoteId == quoteId)
            .OrderBy(d => d.RevisionNo)
            .Select(d => new CustomerDecisionView(
                d.Kind,
                d.RevisionNo,
                d.Name,
                d.Reason,
                d.DecidedAt
            ))
            .ToListAsync(cancellationToken);

    public async Task<Quote> AddWithNextNumberAsync(
        Guid organizationId,
        int year,
        Func<QuoteNumber, Quote> create,
        CancellationToken cancellationToken
    )
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            cancellationToken
        );
        var sequence = await NextSequenceAsync(organizationId, year, cancellationToken);
        var quote = create(new QuoteNumber(year, sequence));
        dbContext.Quotes.Add(quote);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return quote;
    }

    public async Task<IReadOnlyList<Quote>> AddRangeWithNextNumbersAsync(
        Guid organizationId,
        int year,
        int count,
        Func<IReadOnlyList<QuoteNumber>, IReadOnlyList<Quote>> create,
        CancellationToken cancellationToken
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        var last = await ReserveSequencesAsync(organizationId, year, count, cancellationToken);
        var numbers = Enumerable
            .Range(last - count + 1, count)
            .Select(sequence => new QuoteNumber(year, sequence))
            .ToList();
        var quotes = create(numbers);
        dbContext.Quotes.AddRange(quotes);
        await dbContext.SaveChangesAsync(cancellationToken);
        return quotes;
    }

    public Task SaveTrackedAsync(CancellationToken cancellationToken) =>
        dbContext.SaveChangesAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<QuoteDuplicateKey, string>> ListDuplicateKeysAsync(
        CancellationToken cancellationToken
    )
    {
        var rows = await (
            from quote in dbContext.Quotes.AsNoTracking()
            join revision in dbContext.QuoteRevisions.AsNoTracking()
                on quote.Id equals revision.QuoteId
            where revision.RevisionNo == quote.CurrentRevisionNo
            orderby quote.Year, quote.Sequence
            select new
            {
                quote.CustomerId,
                revision.Subject,
                revision.Amount,
                revision.QuoteDate,
                quote.Number,
            }
        ).ToListAsync(cancellationToken);
        var keys = new Dictionary<QuoteDuplicateKey, string>();
        foreach (var row in rows)
        {
            keys.TryAdd(
                new QuoteDuplicateKey(
                    row.CustomerId,
                    QuoteRevision.NormalizeSubject(row.Subject),
                    row.Amount,
                    row.QuoteDate
                ),
                row.Number
            );
        }

        return keys;
    }

    public async Task UpdateAsync(
        Quote quote,
        uint expectedVersion,
        CancellationToken cancellationToken
    )
    {
        var entry = dbContext.Entry(quote);
        entry.Property(q => q.Version).OriginalValue = expectedVersion;

        // Yalnız sürüm alanları değişse de teklif satırı güncellenir: xmin denetlenir ve ilerler.
        entry.Property(q => q.UpdatedAt).IsModified = true;
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new QuoteConcurrencyConflictException();
        }
        catch (DbUpdateException exception) when (IsRevisionNoViolation(exception))
        {
            // Eşzamanlı revizyon aynı numarayı bizden önce aldı (spec 0008 plan R4): aynı çakışma.
            throw new QuoteConcurrencyConflictException();
        }
        catch (DbUpdateException exception) when (IsFrozenRevisionRejection(exception))
        {
            // Sürüm satırı teklif satırından önce yazılır: eşzamanlı bir istek sürümü bizden önce
            // gönderdiyse (dondurduysa) tetikleyici sürüm güncellememizi xmin denetimine varmadan
            // reddeder. Domain ve koruyucu gönderilmiş sürüme değişikliği burada yazdırmaz; bu yalnız
            // yarışta olur ve aynı çakışmadır. İşlem geri alınır.
            throw new QuoteConcurrencyConflictException();
        }
    }

    /// <summary>
    /// Sayacı artırır ve yeni değeri okur (transaction içinde; satır kilidi commit'e kadar tutulur).
    /// Yılın ilk teklifinde satır yoktur: eklenir; eşzamanlı ilk ekleme yarışında birincil anahtar ihlali
    /// alınırsa (EF kayıt noktasına geri döner) satır artık vardır — artırma bir kez daha denenir.
    /// </summary>
    private Task<int> NextSequenceAsync(
        Guid organizationId,
        int year,
        CancellationToken cancellationToken
    ) => ReserveSequencesAsync(organizationId, year, 1, cancellationToken);

    /// <summary>Sayacı <paramref name="count"/> artırır ve son ayrılan sırayı döner (ayrılanlar: son − count + 1 … son).</summary>
    private async Task<int> ReserveSequencesAsync(
        Guid organizationId,
        int year,
        int count,
        CancellationToken cancellationToken
    )
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var updated = await Counter(organizationId, year)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(c => c.Last, c => c.Last + count),
                    cancellationToken
                );
            if (updated == 1)
            {
                return await Counter(organizationId, year)
                    .Select(c => c.Last)
                    .SingleAsync(cancellationToken);
            }

            if (attempt == 0)
            {
                await StartCounterAsync(organizationId, year, cancellationToken);
            }
        }

        throw new InvalidOperationException("Teklif sayacı artırılamadı.");
    }

    private async Task StartCounterAsync(
        Guid organizationId,
        int year,
        CancellationToken cancellationToken
    )
    {
        var counter = QuoteCounter.Start(organizationId, year);
        dbContext.QuoteCounters.Add(counter);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsCounterKeyViolation(exception))
        {
            // Başka bir istek aynı yılın sayacını bizden önce açtı.
        }
        finally
        {
            dbContext.Entry(counter).State = EntityState.Detached;
        }
    }

    private IQueryable<QuoteCounter> Counter(Guid organizationId, int year) =>
        dbContext.QuoteCounters.Where(c => c.OrganizationId == organizationId && c.Year == year);

    /// <summary>
    /// Teklif + geçerli sürüm (son gönderilmiş; TASLAK'ta R0 — spec 0008 Req 7, plan R2) + müşteri unvanı
    /// + sorumlu adı + (varsa) işin numarası (spec 0011, yalnız okuma); hepsi kiracı süzgeçli.
    /// </summary>
    private IQueryable<QuoteRow> Rows() =>
        from quote in dbContext.Quotes.AsNoTracking()
        join revision in dbContext.QuoteRevisions.AsNoTracking() on quote.Id equals revision.QuoteId
        join customer in dbContext.Customers.AsNoTracking() on quote.CustomerId equals customer.Id
        join assignee in dbContext.Users.AsNoTracking() on quote.AssigneeUserId equals assignee.Id
        from draft in dbContext
            .QuoteRevisions.AsNoTracking()
            .Where(d =>
                d.QuoteId == quote.Id && d.SentDate == null && quote.Status == QuoteStatus.Revised
            )
            .DefaultIfEmpty()
        from job in dbContext.Jobs.AsNoTracking().Where(j => j.QuoteId == quote.Id).DefaultIfEmpty()
        from decision in dbContext
            .CustomerDecisions.AsNoTracking()
            .Where(d =>
                d.QuoteId == quote.Id
                && d.RevisionNo == quote.CurrentRevisionNo
                && quote.Status == QuoteStatus.Sent
            )
            .DefaultIfEmpty()
        where revision.RevisionNo == quote.CurrentRevisionNo
        select new QuoteRow
        {
            Id = quote.Id,
            Number = quote.Number,
            Year = quote.Year,
            Sequence = quote.Sequence,
            RevisionNo = revision.RevisionNo,
            Status = quote.Status,
            CustomerId = quote.CustomerId,
            CustomerTitle = customer.Title,
            CustomerSearchKey = customer.SearchKey,
            SearchKey = quote.SearchKey,
            Subject = revision.Subject,
            Amount = revision.Amount,
            QuoteDate = revision.QuoteDate,
            ValidUntil = revision.ValidUntil,
            AssigneeId = quote.AssigneeUserId,
            AssigneeName = assignee.FullName,
            Note = revision.Note,
            UpdatedAt = quote.UpdatedAt,
            Version = quote.Version,
            SentDate = revision.SentDate,
            FirstSentDate = quote.SentDate,
            ClosedDate = quote.ClosedDate,
            LossReason = quote.LossReason,
            ClosingNote = quote.ClosingNote,
            DraftRevisionNo = draft == null ? null : draft.RevisionNo,
            DraftAmount = draft == null ? null : draft.Amount,
            JobNumber = job == null ? null : job.Number,
            CustomerDecision = decision == null ? null : decision.Kind,
        };

    private static readonly System.Linq.Expressions.Expression<Func<QuoteRow, QuoteView>> ToView =
        r => new QuoteView(
            r.Id,
            r.Number,
            r.RevisionNo,
            r.Status,
            r.CustomerId,
            r.CustomerTitle,
            r.Subject,
            r.Amount,
            r.QuoteDate,
            r.ValidUntil,
            r.AssigneeId,
            r.AssigneeName,
            r.Note,
            r.UpdatedAt,
            r.Version,
            r.SentDate,
            r.FirstSentDate,
            r.ClosedDate,
            r.LossReason,
            r.ClosingNote,
            r.DraftRevisionNo,
            r.DraftAmount,
            r.JobNumber,
            r.CustomerDecision
        );

    private static bool IsCounterKeyViolation(DbUpdateException exception) =>
        exception.InnerException
            is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: QuoteCounterConfiguration.KeyName,
            };

    private static bool IsRevisionNoViolation(DbUpdateException exception) =>
        exception.InnerException
            is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: QuoteRevisionConfiguration.RevisionNoIndexName,
            };

    private static bool IsFrozenRevisionRejection(DbUpdateException exception) =>
        exception.InnerException
            is PostgresException
            {
                SqlState: PostgresErrorCodes.RaiseException,
                TableName: QuoteRevisionConfiguration.TableName,
            };

    private static string EscapeLike(string text) =>
        text.Replace(LikeEscape, LikeEscape + LikeEscape, StringComparison.Ordinal)
            .Replace("%", LikeEscape + "%", StringComparison.Ordinal)
            .Replace("_", LikeEscape + "_", StringComparison.Ordinal);

    private sealed class QuoteRow
    {
        public Guid Id { get; init; }

        public string Number { get; init; } = string.Empty;

        public int Year { get; init; }

        public int Sequence { get; init; }

        public int RevisionNo { get; init; }

        public QuoteStatus Status { get; init; }

        public Guid CustomerId { get; init; }

        public string CustomerTitle { get; init; } = string.Empty;

        public string CustomerSearchKey { get; init; } = string.Empty;

        public string SearchKey { get; init; } = string.Empty;

        public string Subject { get; init; } = string.Empty;

        public decimal Amount { get; init; }

        public DateOnly QuoteDate { get; init; }

        public DateOnly? ValidUntil { get; init; }

        public Guid AssigneeId { get; init; }

        public string AssigneeName { get; init; } = string.Empty;

        public string? Note { get; init; }

        public DateTimeOffset UpdatedAt { get; init; }

        public uint Version { get; init; }

        public DateOnly? SentDate { get; init; }

        public DateOnly? FirstSentDate { get; init; }

        public DateOnly? ClosedDate { get; init; }

        public LossReason? LossReason { get; init; }

        public string? ClosingNote { get; init; }

        public int? DraftRevisionNo { get; init; }

        public decimal? DraftAmount { get; init; }

        public string? JobNumber { get; init; }

        public CustomerDecisionKind? CustomerDecision { get; init; }
    }
}
