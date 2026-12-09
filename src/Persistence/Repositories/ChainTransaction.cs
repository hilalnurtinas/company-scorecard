using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Persistence.Contexts;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>
/// Zincir transaction'ı (spec 0011 plan R2): isteğin <see cref="ScorecardDbContext"/>'i üzerinde tek
/// transaction açar; aynı kapsamdaki repository'ler aynı bağlamı kullandığı için onların
/// <c>SaveChanges</c> ve toplu komutları bu transaction'a katılır. İş düşerse commit yapılmaz, transaction
/// geri alınır. Zaten açık bir transaction varsa yenisi açılmaz (ona katılır).
/// </summary>
internal sealed class ChainTransaction(ScorecardDbContext dbContext) : IChainTransaction
{
    public async Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> work,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(work);
        if (dbContext.Database.CurrentTransaction is not null)
        {
            return await work(cancellationToken);
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            cancellationToken
        );
        var result = await work(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}
