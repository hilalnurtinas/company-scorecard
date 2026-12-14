using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Persistence;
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

    public async Task<JobView?> GetByQuoteIdAsync(Guid quoteId, CancellationToken cancellationToken)
    {
        var job = await dbContext
            .Jobs.AsNoTracking()
            .Where(j => j.QuoteId == quoteId)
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

                // Kapatanın yalnız adı (spec 0031 Req 10); kullanıcı da kiracı süzgeçlidir.
                ClosedByName = dbContext
                    .Users.Where(u => u.Id == j.ClosedBy)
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
            job.CancelReason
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
            throw new JobConcurrencyConflictException(job.Status);
        }
        catch (DbUpdateException exception) when (IsTransitionRejected(exception))
        {
            // Plan 0031 R2: eşzamanlı satır işlemi tamamlamayı geçersiz kıldı ya da iş bu arada kapandı.
            throw new JobConcurrencyConflictException(job.Status);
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
            throw new JobConcurrencyConflictException(job.Status);
        }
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
