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
/// İşler (spec 0011); her sorgu (sayaç artırması dahil) kiracı filtresinden geçer — filtre atlanmaz, ham
/// SQL yok. Numara: kurum sayacı satırı <c>ExecuteUpdate</c> ile atomik artırılır (satır kilidi
/// eşzamanlıları commit'e kadar sıraya koyar) ve iş aynı transaction'da eklenir (0006 deseni, plan R6).
/// Açık bir zincir transaction'ı varsa ona katılır (plan R2); yoksa kendi transaction'ını açar. Spec 0031: geçiş
/// <c>xmin</c> sürüm denetimlidir; veritabanı tetikleyicisinin retleri (<c>SCJ02</c>, <c>SCJ03</c>) çakışmaya çevrilir.
/// Spec 0033 (plan R4): süresiz uzatma işin satırını <c>ExecuteUpdate</c> ile kilitler (sayaç deseni; ham SQL yok) ve
/// son dönemi kilit altında yeniden okur — eşzamanlı ikinci uzatma bekler, sonra eklenecek ay bulmaz. Spec 0034: uzatma
/// sorgusu ve kilidi sonlandırılmış işi dışlar (plan R3); sonlandırmada son aydan sonraki satırlar, izlenen işin
/// satır listesinden çıkarıldıkları için aynı sürüm denetimli kayıtta EF ile silinir (ham SQL yok, satırlar kiracı
/// süzgeçli okumadan; plan R4).
/// </summary>
internal sealed class JobRepository(ScorecardDbContext dbContext) : IJobRepository
{
    public async Task<Job> AddWithNextNumberAsync(
        Guid organizationId,
        Func<JobNumber, Job> create,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(create);
        await using var ownTransaction = dbContext.Database.CurrentTransaction is null
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var sequence = await NextSequenceAsync(organizationId, cancellationToken);
        var job = create(new JobNumber(sequence));
        dbContext.Jobs.Add(job);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsQuoteJobViolation(exception))
        {
            // Eşzamanlı bir kazanma aynı teklifin işini bizden önce açtı (plan R6): teklif değişti.
            throw new QuoteConcurrencyConflictException();
        }

        if (ownTransaction is not null)
        {
            await ownTransaction.CommitAsync(cancellationToken);
        }

        return job;
    }

    public Task<JobView?> GetByQuoteIdAsync(Guid quoteId, CancellationToken cancellationToken) =>
        GetViewAsync(dbContext.Jobs.Where(j => j.QuoteId == quoteId), cancellationToken);

    public Task<JobView?> GetViewByIdAsync(Guid jobId, CancellationToken cancellationToken) =>
        GetViewAsync(dbContext.Jobs.Where(j => j.Id == jobId), cancellationToken);

    public async Task<JobDetailView?> GetDetailByIdAsync(
        Guid jobId,
        CancellationToken cancellationToken
    )
    {
        var view = await GetViewByIdAsync(jobId, cancellationToken);
        if (view is null)
        {
            return null;
        }

        // Müşteri iç, teklif sol birleşim (spec 0036 plan R5): teklifsiz işin de kaynağı okunur; hepsi kiracı süzgeçli.
        var source = await (
            from job in dbContext.Jobs.AsNoTracking()
            join customer in dbContext.Customers.AsNoTracking() on job.CustomerId equals customer.Id
            from quote in dbContext
                .Quotes.AsNoTracking()
                .Where(q => q.Id == job.QuoteId)
                .DefaultIfEmpty()
            where job.Id == jobId
            select new
            {
                customer.Title,
                QuoteId = quote == null ? (Guid?)null : quote.Id,
                QuoteNumber = quote == null ? null : quote.Number,
                job.Subject,
            }
        ).SingleOrDefaultAsync(cancellationToken);
        return source is null
            ? null
            : new JobDetailView(
                view,
                source.Title,
                source.QuoteId,
                source.QuoteNumber,
                source.Subject
            );
    }

    public async Task<IReadOnlyList<JobEventView>> ListEventsAsync(
        Guid jobId,
        CancellationToken cancellationToken
    ) =>
        // Plan 0037 R2: varlık iş olan iş olayları ∪ varlık işin teklifi olan kazanma olayı, tek sorguda; satır Geçmiş'iyle
        // aynı sıra (OccurredAt, Sequence). İş, teklif, kullanıcı ve olay kaydı kiracı süzgeçlidir; başka kurumun işi
        // bulunmaz, liste boş döner.
        await (
            from job in dbContext.Jobs.AsNoTracking()
            from quote in dbContext
                .Quotes.AsNoTracking()
                .Where(q => q.Id == job.QuoteId)
                .DefaultIfEmpty()
            from entry in dbContext.EventLog.AsNoTracking()
            join user in dbContext.Users.AsNoTracking() on entry.UserId equals user.Id
            where
                job.Id == jobId
                && (
                    (
                        entry.EntityType == EventLogEntry.JobEntityType
                        && entry.EntityId == job.Id
                        && (
                            entry.Type == EventLogType.JobOpened
                            || entry.Type == EventLogType.JobEnded
                            || entry.Type == EventLogType.JobCompleted
                            || entry.Type == EventLogType.JobCancelled
                        )
                    )
                    || (
                        quote != null
                        && entry.EntityType == EventLogEntry.QuoteEntityType
                        && entry.EntityId == quote.Id
                        && entry.Type == EventLogType.Won
                    )
                )
            orderby entry.OccurredAt, entry.Sequence
            select new JobEventView(
                entry.Type,
                entry.OccurredAt,
                user.FullName,
                entry.Type == EventLogType.Won ? quote!.Number : null,
                entry.Type == EventLogType.JobEnded ? entry.EndPeriod : null
            )
        ).ToListAsync(cancellationToken);

    private async Task<JobView?> GetViewAsync(
        IQueryable<Job> source,
        CancellationToken cancellationToken
    )
    {
        var job = await source
            .AsNoTracking()
            .Select(j => new
            {
                j.Id,
                j.Number,
                j.Status,
                j.ContractAmount,
                j.WonDate,
                j.Template,
                j.Installments,
                j.StartPeriod,
                j.Version,
                j.ClosedOn,
                j.CancelReason,
                j.MonthlyAmount,
                j.EndedPeriod,
                j.EndedOn,

                // Kapatanın yalnız adı (spec 0031 Req 10); kullanıcı da kiracı süzgeçlidir.
                ClosedByName = dbContext
                    .Users.Where(u => u.Id == j.ClosedBy)
                    .Select(u => u.FullName)
                    .FirstOrDefault(),

                // Sonlandıranın yalnız adı (spec 0034 Req 8).
                EndedByName = dbContext
                    .Users.Where(u => u.Id == j.EndedBy)
                    .Select(u => u.FullName)
                    .FirstOrDefault(),
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (job is null)
        {
            return null;
        }

        var lines = await dbContext
            .RevenueLines.AsNoTracking()
            .Where(l => l.JobId == job.Id)
            .OrderBy(l => l.Period)
            .ThenBy(l => l.Sequence)
            .Select(l => new RevenueLineView(l.Id, l.Period, l.Amount, l.Status))
            .ToListAsync(cancellationToken);
        return new JobView(
            job.Id,
            job.Number,
            job.Status,
            job.ContractAmount,
            job.WonDate,
            job.Template,
            job.Installments,
            job.StartPeriod,
            lines,
            job.Version,
            job.ClosedOn,
            job.ClosedByName,
            job.CancelReason,
            job.MonthlyAmount,
            job.EndedPeriod,
            job.EndedOn,
            job.EndedByName
        );
    }

    public Task<Job?> GetForUpdateAsync(Guid jobId, CancellationToken cancellationToken) =>
        dbContext
            .Jobs.Include(j => j.Lines)
            .SingleOrDefaultAsync(j => j.Id == jobId, cancellationToken);

    public async Task UpdateAsync(
        Job job,
        uint expectedVersion,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(job);
        dbContext.Entry(job).Property(j => j.Version).OriginalValue = expectedVersion;
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw Conflict(job);
        }
        catch (DbUpdateException exception) when (IsTransitionRejected(exception))
        {
            // Plan 0031 R2: eşzamanlı satır işlemi tamamlamayı geçersiz kıldı ya da iş bu arada kapandı.
            throw Conflict(job);
        }

        // Plan 0031 R2 (AC-7): işin satırı artık bu transaction'da kilitli — satır yazımı (tetikleyicinin FOR SHARE'i)
        // commit'e kadar bekler; kilitten önce commit olan satır işlemi ise yeni okumada görünür. Satırlar geçişin
        // okuduğu hâlden farklıysa (ör. iptal okunduktan sonra tahsil edilen satır) geçiş eski veriye dayanır: hiçbir
        // şey yazılmaz.
        var current = await dbContext
            .RevenueLines.AsNoTracking()
            .Where(l => l.JobId == job.Id)
            .Select(l => new
            {
                l.Id,
                l.Status,
                l.Amount,
            })
            .ToListAsync(cancellationToken);
        var read = job.Lines.Select(l => new
        {
            l.Id,
            l.Status,
            l.Amount,
        });
        if (!current.ToHashSet().SetEquals(read))
        {
            throw Conflict(job);
        }
    }

    public async Task<Period?> GetLastReversedPeriodAsync(
        Guid jobId,
        CancellationToken cancellationToken
    )
    {
        // Geri alma kaydı ve satır kiracı süzgeçlidir; dönemler azdır, en büyüğü bellekte seçilir.
        var periods = await (
            from reversal in dbContext.CollectionReversals.AsNoTracking()
            join line in dbContext.RevenueLines.AsNoTracking()
                on reversal.RevenueLineId equals line.Id
            where line.JobId == jobId
            select line.Period
        )
            .Distinct()
            .ToListAsync(cancellationToken);
        return periods.Count == 0 ? null : periods.Max();
    }

    public async Task<IReadOnlyList<Guid>> ListOpenEndedDueAsync(
        Period horizon,
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .Jobs.AsNoTracking()
            .Where(j =>
                j.Template == AllocationTemplate.RecurringOpenEnded
                && j.Status == JobStatus.Active
                && j.EndedPeriod == null
            )
            .Where(j => !dbContext.RevenueLines.Any(l => l.JobId == j.Id && l.Period >= horizon))
            .OrderBy(j => j.Id)
            .Select(j => j.Id)
            .ToListAsync(cancellationToken);

    public async Task<Job?> LockOpenEndedForExtensionAsync(
        Guid jobId,
        CancellationToken cancellationToken
    )
    {
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "Süresiz uzatma açık bir transaction içinde yürür."
            );
        }

        // Satır kilidi (SELECT … FOR UPDATE yerine, kiracı süzgeçli): değer değişmez, kilit commit'e kadar tutulur.
        // READ COMMITTED'te bekleyen ikinci uzatma, birincinin commit'inden sonra koşulu yeniden değerlendirir: iş bu
        // arada kapandıysa ya da sonlandırıldıysa (spec 0034 plan R3) 0 satır (kapalı işe dokunulmaz — 0031 tetikleyicileri,
        // plan R5).
        var locked = await dbContext
            .Jobs.Where(j =>
                j.Id == jobId
                && j.Template == AllocationTemplate.RecurringOpenEnded
                && j.Status == JobStatus.Active
                && j.EndedPeriod == null
            )
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(j => j.ContractAmount, j => j.ContractAmount),
                cancellationToken
            );
        if (locked == 0)
        {
            return null;
        }

        // Kilit altında yeni okuma: eşzamanlı uzatmanın commit ettiği satırlar ve sözleşme tutarı görünür.
        return await dbContext
            .Jobs.Include(j => j.Lines)
            .SingleAsync(j => j.Id == jobId, cancellationToken);
    }

    public async Task SaveOpenEndedExtensionAsync(Job job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        foreach (var line in job.Lines)
        {
            if (dbContext.Entry(line).State == EntityState.Detached)
            {
                dbContext.RevenueLines.Add(line);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public void Detach(Job job)
    {
        ArgumentNullException.ThrowIfNull(job);
        foreach (var line in job.Lines)
        {
            dbContext.Entry(line).State = EntityState.Detached;
        }

        dbContext.Entry(job).State = EntityState.Detached;
    }

    /// <summary>
    /// Sayacı artırır ve yeni değeri okur (transaction içinde; satır kilidi commit'e kadar tutulur).
    /// Kurumun ilk işinde satır yoktur: eklenir; eşzamanlı ilk ekleme yarışında birincil anahtar ihlali
    /// alınırsa (EF kayıt noktasına geri döner) satır artık vardır — artırma bir kez daha denenir.
    /// </summary>
    private async Task<int> NextSequenceAsync(
        Guid organizationId,
        CancellationToken cancellationToken
    )
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var updated = await Counter(organizationId)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(c => c.Last, c => c.Last + 1),
                    cancellationToken
                );
            if (updated == 1)
            {
                return await Counter(organizationId)
                    .Select(c => c.Last)
                    .SingleAsync(cancellationToken);
            }

            if (attempt == 0)
            {
                await StartCounterAsync(organizationId, cancellationToken);
            }
        }

        throw new InvalidOperationException("İş sayacı artırılamadı.");
    }

    private async Task StartCounterAsync(Guid organizationId, CancellationToken cancellationToken)
    {
        var counter = JobCounter.Start(organizationId);
        dbContext.JobCounters.Add(counter);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsCounterKeyViolation(exception))
        {
            // Başka bir istek kurumun sayacını bizden önce açtı.
        }
        finally
        {
            dbContext.Entry(counter).State = EntityState.Detached;
        }
    }

    private IQueryable<JobCounter> Counter(Guid organizationId) =>
        dbContext.JobCounters.Where(c => c.OrganizationId == organizationId);

    /// <summary>Çakışma iletisi denenen işleme göre: kapanış (TAMAMLANDI, İPTAL) ya da sonlandırma (iş AKTİF kalır).</summary>
    private static JobConcurrencyConflictException Conflict(Job job) =>
        job.Status == JobStatus.Active
            ? JobConcurrencyConflictException.Ending()
            : new JobConcurrencyConflictException(job.Status);

    private static bool IsCounterKeyViolation(DbUpdateException exception) =>
        exception.InnerException
            is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: JobCounterConfiguration.KeyName,
            };

    private static bool IsTransitionRejected(DbUpdateException exception) =>
        exception.InnerException
            is PostgresException
            {
                SqlState: JobConfiguration.OpenLinesSqlState or JobConfiguration.ClosedJobSqlState,
            };

    private static bool IsQuoteJobViolation(DbUpdateException exception) =>
        exception.InnerException
            is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: JobConfiguration.QuoteIndexName,
            };
}
