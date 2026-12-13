using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Targets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace CompanyScorecard.Persistence.Interceptors;

/// <summary>
/// Salt ekleme koruyucusu (docs/domain.md değişmez 3; spec 0007 plan R1, katman b): kayıt anında
/// değiştirilmiş ya da silinmek üzere işaretlenmiş bir <see cref="EventLogEntry"/> varsa hiçbir şey
/// yazılmadan istisna atılır. Spec 0008 (plan R1): gönderim tarihi (orijinal değeri) dolu bir
/// <see cref="QuoteRevision"/>'ın değişikliği ve her <see cref="QuoteRevision"/> silmesi de reddedilir;
/// taslak sürümün düzenlenmesi ve gönderilmesi (gönderim tarihinin ilk kez dolması) geçer. Spec 0013 (plan
/// R3): <see cref="CollectionReversal"/> (geri alma kaydı) değiştirilemez ve silinemez. Spec 0015 (plan
/// R3): <see cref="TargetChange"/> (hedef tarihçesi) değiştirilemez ve silinemez. Spec 0030: <see cref="CustomerDecision"/>
/// (müşteri kararı) değiştirilemez ve silinemez. Durumsuzdur;
/// tek örnek tüm bağlamlarda paylaşılır.
/// </summary>
public sealed class AppendOnlyGuard : SaveChangesInterceptor
{
    public const string Message = "Olay kaydı salt eklemedir: güncellenemez ve silinemez.";

    public const string RevisionMessage =
        "Teklif sürümleri salt eklemedir: gönderilmiş sürüm güncellenemez, sürüm silinemez.";

    public const string ReversalMessage =
        "Tahsilat geri alma kaydı salt eklemedir: güncellenemez ve silinemez.";

    public const string TargetHistoryMessage =
        "Hedef tarihçesi salt eklemedir: güncellenemez ve silinemez.";

    public const string CustomerDecisionMessage =
        "Müşteri kararı salt eklemedir: güncellenemez ve silinemez.";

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

        if (
            context
                .ChangeTracker.Entries<QuoteRevision>()
                .Any(e =>
                    e.State == EntityState.Deleted
                    || (
                        e.State == EntityState.Modified
                        && e.Property(r => r.SentDate).OriginalValue is not null
                    )
                )
        )
        {
            throw new InvalidOperationException(RevisionMessage);
        }

        if (
            context
                .ChangeTracker.Entries<CollectionReversal>()
                .Any(e => e.State is EntityState.Modified or EntityState.Deleted)
        )
        {
            throw new InvalidOperationException(ReversalMessage);
        }

        if (
            context
                .ChangeTracker.Entries<TargetChange>()
                .Any(e => e.State is EntityState.Modified or EntityState.Deleted)
        )
        {
            throw new InvalidOperationException(TargetHistoryMessage);
        }

        if (
            context
                .ChangeTracker.Entries<CustomerDecision>()
                .Any(e => e.State is EntityState.Modified or EntityState.Deleted)
        )
        {
            throw new InvalidOperationException(CustomerDecisionMessage);
        }
    }
}
