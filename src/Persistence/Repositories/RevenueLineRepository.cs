using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Persistence.Configurations;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>
/// Gelir planı satırları (Collections; spec 0012). Her sorgu — satır, iş, müşteri, teklif, kullanıcı ve
/// olay birleşimleri dahil — kiracı filtresinden geçer; filtre atlanmaz, ham SQL yok. Liste ve özet
/// veritabanında hesaplanır (plan R3, R8): GECİKTİ "BEKLİYOR ve dönem &lt; bu ayın ilk günü"dür, satır
/// başına durum Application'da aynı kuralla (<see cref="RevenueLineState"/>) yazılır. Spec 0013: geri alma
/// kaydı yalnız eklenir; geri alma olayının gerekçesi olay listesine geri alma kaydından birleşir. Arama katlanmış
/// <c>search_key</c>'lerde kaçışlı <c>LIKE</c>. Kayıt <c>xmin</c> sürüm denetimlidir; açık bir zincir
/// transaction'ı varsa ona katılır.
/// </summary>
internal sealed class RevenueLineRepository(ScorecardDbContext dbContext) : IRevenueLineRepository
{
    private const string LikeEscape = "\\";

    public async Task<RevenueLinePageResult> ListAsync(
        RevenueLineFilter filter,
        string? foldedSearch,
        int page,
        Period currentMonth,
        CancellationToken cancellationToken
    )
    {
        var query = Rows();
        query = filter switch
        {
            // Spec 0031 Req 8: iptal edilmiş işin tahsil edilmemiş satırı Açık ve GECİKTİ'de görünmez.
            RevenueLineFilter.Open => query.Where(r =>
                r.Status == RevenueLineStatus.Pending && r.JobStatus != JobStatus.Cancelled
            ),
            RevenueLineFilter.Overdue => query.Where(r =>
                r.Status == RevenueLineStatus.Pending
                && r.Period < currentMonth
                && r.JobStatus != JobStatus.Cancelled
            ),
            RevenueLineFilter.Collected => query.Where(r =>
                r.Status == RevenueLineStatus.Collected
            ),
            _ => query,
        };

        if (!string.IsNullOrEmpty(foldedSearch))
        {
            var pattern = "%" + EscapeLike(foldedSearch) + "%";
            query = query.Where(r =>
                EF.Functions.Like(r.JobSearchKey, pattern, LikeEscape)
                || EF.Functions.Like(r.CustomerSearchKey, pattern, LikeEscape)
            );
        }

        var organizationTotal = await dbContext.RevenueLines.CountAsync(cancellationToken);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(r => r.Period)
            .ThenBy(r => r.JobSequence)
            .ThenBy(r => r.Sequence)
            .Skip((page - 1) * IRevenueLineRepository.PageSize)
            .Take(IRevenueLineRepository.PageSize)
            .Select(r => new RevenueLineListView(
                r.Id,
                r.JobNumber,
                r.CustomerTitle,
                r.Period,
                r.Amount,
                r.Status,
                r.CollectedDate,
                r.JobStatus
            ))
            .ToListAsync(cancellationToken);
        return new RevenueLinePageResult(items, total, organizationTotal);
    }

    public async Task<CollectionSummaryView> GetSummaryAsync(
        Period currentMonth,
        CancellationToken cancellationToken
    )
    {
        var monthStart = currentMonth.FirstDay;
        var nextMonthStart = currentMonth.AddMonths(1).FirstDay;

        // Tek sorgu: koşullu toplamlar (SUM/COUNT … FILTER) tek gruplamada. Spec 0031 (plan R5): iptal edilmiş işin
        // tahsil edilmemiş satırları geciken ve bekleyene girmez; tahsil edilmiş satırları gerçekleşmede kalır.
        var summary = await (
            from line in dbContext.RevenueLines.AsNoTracking()
            join job in dbContext.Jobs.AsNoTracking() on line.JobId equals job.Id
            select new
            {
                line.Amount,
                line.CollectedDate,
                line.Period,
                line.Status,
                Open = line.Status == RevenueLineStatus.Pending
                    && job.Status != JobStatus.Cancelled,
            }
        )
            .GroupBy(l => 1)
            .Select(g => new CollectionSummaryView(
                g.Where(l =>
                        l.Status == RevenueLineStatus.Collected
                        && l.CollectedDate >= monthStart
                        && l.CollectedDate < nextMonthStart
                    )
                    .Sum(l => l.Amount),
                g.Count(l =>
                    l.Status == RevenueLineStatus.Collected
                    && l.CollectedDate >= monthStart
                    && l.CollectedDate < nextMonthStart
                ),
                g.Where(l => l.Open && l.Period < currentMonth).Sum(l => l.Amount),
                g.Count(l => l.Open && l.Period < currentMonth),
                g.Where(l => l.Open && l.Period >= currentMonth).Sum(l => l.Amount),
                g.Count(l => l.Open && l.Period >= currentMonth)
            ))
            .SingleOrDefaultAsync(cancellationToken);
        return summary ?? new CollectionSummaryView(0, 0, 0, 0, 0, 0);
    }

    public Task<RevenueLineDetailView?> GetDetailAsync(
        Guid id,
        CancellationToken cancellationToken
    ) =>
        (
            from row in Rows()
            // Sol birleşim (spec 0036 plan R5): teklifsiz işin satırı da okunur.
            from quote in dbContext
                .Quotes.AsNoTracking()
                .Where(q => q.Id == row.QuoteId)
                .DefaultIfEmpty()
            from user in dbContext
                .Users.AsNoTracking()
                .Where(u => u.Id == row.CollectedBy)
                .DefaultIfEmpty()
            where row.Id == id
            select new RevenueLineDetailView(
                row.Id,
                row.JobId,
                row.JobNumber,
                row.CustomerTitle,
                quote == null ? null : quote.Id,
                quote == null ? null : quote.Number,
                row.Subject,
                row.WonDate,
                row.Period,
                row.Amount,
                row.Status,
                row.CollectedDate,
                row.CollectedNote,
                user == null ? null : user.FullName,
                row.CollectedAt,
                row.Version,
                row.JobStatus
            )
        ).SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<RevenueLineEventView>> ListEventsAsync(
        Guid id,
        CancellationToken cancellationToken
    )
    {
        var lineEvents = await (
            from entry in dbContext.EventLog.AsNoTracking()
            join user in dbContext.Users.AsNoTracking() on entry.UserId equals user.Id
            // Gerekçe olay kaydında değil geri alma kaydındadır (spec 0013 Req 7): ilgili varlıkla birleşir.
            from reversal in dbContext
                .CollectionReversals.AsNoTracking()
                .Where(r =>
                    entry.Type == EventLogType.CollectionReversed && r.Id == entry.RelatedEntityId
                )
                .DefaultIfEmpty()
            // Bölmede kalan satırın bugünkü tutarı (kalan satır sonradan tahsil edilip bölünmüş olabilir).
            from related in dbContext
                .RevenueLines.AsNoTracking()
                .Where(l => entry.Type == EventLogType.LineSplit && l.Id == entry.RelatedEntityId)
                .DefaultIfEmpty()
            where
                entry.EntityType == EventLogEntry.RevenueLineEntityType
                && (entry.EntityId == id || entry.RelatedEntityId == id)
            orderby entry.OccurredAt, entry.Sequence
            select new
            {
                entry.Sequence,
                View = new RevenueLineEventView(
                    entry.Type,
                    entry.EntityId,
                    entry.RelatedEntityId,
                    entry.Amount,
                    entry.RemainingAmount,
                    entry.Period,
                    entry.Date,
                    entry.PastMonthCorrection,
                    entry.OccurredAt,
                    user.FullName,
                    reversal == null ? null : reversal.Reason,
                    related == null ? null : related.Amount,
                    null
                ),
            }
        ).ToListAsync(cancellationToken);

        // Spec 0031 Req 11 (plan R6): satırın işinin geçiş olayları (varlık iş); gerekçe olayda yoktur. Spec 0034: işin
        // sonlandırma olayı satır Geçmiş'inde yoktur (sözleşmede satır olayı türü değil; teklif Geçmiş'inde görünür).
        // Spec 0036 Req 10: teklifsiz işin açılış olayı satır Geçmiş'indedir.
        var jobEvents = await (
            from line in dbContext.RevenueLines.AsNoTracking()
            join entry in dbContext.EventLog.AsNoTracking() on line.JobId equals entry.EntityId
            join user in dbContext.Users.AsNoTracking() on entry.UserId equals user.Id
            where
                line.Id == id
                && entry.EntityType == EventLogEntry.JobEntityType
                && (
                    entry.Type == EventLogType.JobCompleted
                    || entry.Type == EventLogType.JobCancelled
                    || entry.Type == EventLogType.JobOpened
                )
            select new
            {
                entry.Sequence,
                View = new RevenueLineEventView(
                    entry.Type,
                    entry.EntityId,
                    entry.RelatedEntityId,
                    entry.Amount,
                    null,
                    null,
                    null,
                    null,
                    entry.OccurredAt,
                    user.FullName,
                    null,
                    null,
                    entry.JobNumber
                ),
            }
        ).ToListAsync(cancellationToken);

        return
        [
            .. lineEvents
                .Concat(jobEvents)
                .OrderBy(e => e.View.OccurredAt)
                .ThenBy(e => e.Sequence)
                .Select(e => e.View),
        ];
    }

    public async Task<CollectableLine?> GetForUpdateAsync(
        Guid id,
        CancellationToken cancellationToken
    )
    {
        var line = await dbContext.RevenueLines.SingleOrDefaultAsync(
            l => l.Id == id,
            cancellationToken
        );
        if (line is null)
        {
            return null;
        }

        var job = await dbContext
            .Jobs.AsNoTracking()
            .Where(j => j.Id == line.JobId)
            .Select(j => new
            {
                j.Number,
                j.WonDate,
                j.Status,
                j.QuoteId,
            })
            .SingleAsync(cancellationToken);
        return new CollectableLine(line, job.Number, job.WonDate, job.Status)
        {
            IsDirect = job.QuoteId == null,
        };
    }

    public void Add(RevenueLine remainder) => dbContext.RevenueLines.Add(remainder);

    public void AddReversal(CollectionReversal reversal) =>
        dbContext.CollectionReversals.Add(reversal);

    public async Task UpdateAsync(
        RevenueLine line,
        uint expectedVersion,
        CancellationToken cancellationToken
    )
    {
        dbContext.Entry(line).Property(l => l.Version).OriginalValue = expectedVersion;
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new RevenueLineConcurrencyConflictException();
        }
        catch (DbUpdateException exception) when (IsJobClosed(exception))
        {
            // Plan 0031 R2: eşzamanlı bir iş geçişi satırın işini bu arada kapattı.
            throw new RevenueLineConcurrencyConflictException();
        }
    }

    public async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsJobClosed(exception))
        {
            throw new RevenueLineConcurrencyConflictException();
        }
    }

    private static bool IsJobClosed(DbUpdateException exception) =>
        exception.InnerException
            is PostgresException { SqlState: JobConfiguration.LineOfClosedJobSqlState };

    /// <summary>
    /// Satır + işi (numara, sıra, kazanma tarihi, arama anahtarı, teklif, konu) + müşteri; hepsi kiracı süzgeçli. Teklife
    /// birleşmez: teklifsiz işin satırı listede, aramada ve özette görünür (spec 0036).
    /// </summary>
    private IQueryable<LineRow> Rows() =>
        from line in dbContext.RevenueLines.AsNoTracking()
        join job in dbContext.Jobs.AsNoTracking() on line.JobId equals job.Id
        join customer in dbContext.Customers.AsNoTracking() on job.CustomerId equals customer.Id
        select new LineRow
        {
            Id = line.Id,
            Sequence = line.Sequence,
            JobId = job.Id,
            Period = line.Period,
            Amount = line.Amount,
            Status = line.Status,
            CollectedDate = line.CollectedDate,
            CollectedNote = line.CollectedNote,
            CollectedBy = line.CollectedBy,
            CollectedAt = line.CollectedAt,
            Version = line.Version,
            JobNumber = job.Number,
            JobSequence = job.Sequence,
            JobSearchKey = job.SearchKey,
            WonDate = job.WonDate,
            QuoteId = job.QuoteId,
            Subject = job.Subject,
            JobStatus = job.Status,
            CustomerTitle = customer.Title,
            CustomerSearchKey = customer.SearchKey,
        };

    private static string EscapeLike(string text) =>
        text.Replace(LikeEscape, LikeEscape + LikeEscape, StringComparison.Ordinal)
            .Replace("%", LikeEscape + "%", StringComparison.Ordinal)
            .Replace("_", LikeEscape + "_", StringComparison.Ordinal);

    private sealed class LineRow
    {
        public Guid Id { get; init; }

        public long Sequence { get; init; }

        public Guid JobId { get; init; }

        public Period Period { get; init; }

        public decimal Amount { get; init; }

        public RevenueLineStatus Status { get; init; }

        public DateOnly? CollectedDate { get; init; }

        public string? CollectedNote { get; init; }

        public Guid? CollectedBy { get; init; }

        public DateTimeOffset? CollectedAt { get; init; }

        public uint Version { get; init; }

        public string JobNumber { get; init; } = string.Empty;

        public int JobSequence { get; init; }

        public string JobSearchKey { get; init; } = string.Empty;

        public DateOnly WonDate { get; init; }

        public Guid? QuoteId { get; init; }

        public string? Subject { get; init; }

        public JobStatus JobStatus { get; init; }

        public string CustomerTitle { get; init; } = string.Empty;

        public string CustomerSearchKey { get; init; } = string.Empty;
    }
}
