using CompanyScorecard.Domain.EventLog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace CompanyScorecard.Persistence.Interceptors;

/// <summary>
/// Salt ekleme koruyucusu (docs/domain.md değişmez 3; spec 0007 plan R1, katman b): kayıt anında
/// değiştirilmiş ya da silinmek üzere işaretlenmiş bir <see cref="EventLogEntry"/> varsa hiçbir şey
/// yazılmadan istisna atılır. Durumsuzdur; tek örnek tüm bağlamlarda paylaşılır.
/// </summary>
public sealed class AppendOnlyGuard : SaveChangesInterceptor
{
    public const string Message = "Olay kaydı salt eklemedir: güncellenemez ve silinemez.";

    public static AppendOnlyGuard Instance { get; } = new();

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result
    )
    {
        Check(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default
    )
    {
        Check(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private static void Check(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        context.ChangeTracker.DetectChanges();
        if (
            context
                .ChangeTracker.Entries<EventLogEntry>()
                .Any(e => e.State is EntityState.Modified or EntityState.Deleted)
        )
        {
            throw new InvalidOperationException(Message);
        }
    }
}
