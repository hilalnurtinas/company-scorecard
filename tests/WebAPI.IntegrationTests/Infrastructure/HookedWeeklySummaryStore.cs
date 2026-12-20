using System.Collections.Concurrent;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Notifications;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

/// <summary>
/// Haftalık özet yarış testleri için (review 0038 L-1): bir kurumda haftanın gönderim kayıtları okunduktan SONRA, alma
/// (claim) öncesi buluşma noktası. Kayıtlı kurumda ilk <c>parties</c> çalıştırma birbirini bekler (hepsi aynı kayıtları
/// görmüş olur), sonra birlikte alır; kaydı olmayan kurumlarda depo aynen davranır. Ayrıca gönderim sonrası kayıt
/// yazımının düşmesi benzetilebilir (L-3).
/// </summary>
public sealed class WeeklySummaryHooks
{
    private readonly ConcurrentDictionary<Guid, Rendezvous> _afterListDispatches = new();
    private readonly ConcurrentDictionary<Guid, bool> _failFirstSentSave = new();

    /// <summary>
    /// Review 0038 L-3: kurumda gönderildi olarak işaretlenmiş ilk kaydın yazımı bir kez veritabanı hatasıyla düşer
    /// (e-posta gitmiş, sonuç yazılamamış).
    /// </summary>
    public void FailFirstSentSave(Guid organizationId) => _failFirstSentSave[organizationId] = true;

    /// <summary>Hata iletisine konan işaret: loglanmamalı (KVKK testi).</summary>
    public const string SaveFailureMarker = "gizli-kayit-ayrintisi@x-test.example";

    internal void ThrowIfSentSaveFails(Guid? organizationId, WeeklySummaryDispatch dispatch)
    {
        if (
            dispatch.Status == WeeklySummaryDispatchStatus.Sent
            && organizationId is { } id
            && _failFirstSentSave.TryRemove(id, out _)
        )
        {
            throw new DbUpdateException($"Benzetilmiş kayıt hatası: {SaveFailureMarker}");
        }
    }

    public void RendezvousAfterListDispatches(Guid organizationId, int parties) =>
        _afterListDispatches[organizationId] = new Rendezvous(parties);

    /// <summary>Kayıtlı buluşmaya bütün taraflar geldi mi (bariyerin gerçekten çalıştığının kanıtı).</summary>
    public bool AllArrived(Guid organizationId) =>
        _afterListDispatches.TryGetValue(organizationId, out var rendezvous) && rendezvous.Done;

    internal Task FireAfterListDispatchesAsync(Guid? organizationId) =>
        organizationId is { } id && _afterListDispatches.TryGetValue(id, out var rendezvous)
            ? rendezvous.ArriveAsync()
            : Task.CompletedTask;

    private sealed class Rendezvous(int parties)
    {
        private readonly TaskCompletionSource _all = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        private int _arrived;

        public bool Done => _all.Task.IsCompletedSuccessfully;

        public Task ArriveAsync()
        {
            if (Interlocked.Increment(ref _arrived) >= parties)
            {
                _all.TrySetResult();
            }

            // Takılı kalan bir test sonsuza dek beklemesin.
            return _all.Task.WaitAsync(TimeSpan.FromSeconds(30));
        }
    }
}

/// <summary>Gerçek özet deposunu saran, gönderim kayıtlarını okuduktan sonra <see cref="WeeklySummaryHooks"/> çağıran depo.</summary>
internal sealed class HookedWeeklySummaryStore(
    IWeeklySummaryStore inner,
    ITenantContext tenant,
    WeeklySummaryHooks hooks
) : IWeeklySummaryStore
{
    public Task<WeeklySummaryUserView?> GetUserAsync(
        Guid userId,
        CancellationToken cancellationToken
    ) => inner.GetUserAsync(userId, cancellationToken);

    public Task SetPreferenceAsync(
        Guid userId,
        bool enabled,
        DateTimeOffset now,
        CancellationToken cancellationToken
    ) => inner.SetPreferenceAsync(userId, enabled, now, cancellationToken);

    public Task<IReadOnlyList<WeeklySummaryUserView>> ListActiveUsersAsync(
        CancellationToken cancellationToken
    ) => inner.ListActiveUsersAsync(cancellationToken);

    public async Task<IReadOnlyList<WeeklySummaryDispatch>> ListDispatchesAsync(
        DateOnly weekStart,
        CancellationToken cancellationToken
    )
    {
        var dispatches = await inner.ListDispatchesAsync(weekStart, cancellationToken);
        await hooks.FireAfterListDispatchesAsync(tenant.OrganizationId);
        return dispatches;
    }

    public Task<bool> TryAddDispatchAsync(
        WeeklySummaryDispatch dispatch,
        CancellationToken cancellationToken
    ) => inner.TryAddDispatchAsync(dispatch, cancellationToken);

    public Task<bool> TrySaveDispatchAsync(
        WeeklySummaryDispatch dispatch,
        CancellationToken cancellationToken
    )
    {
        hooks.ThrowIfSentSaveFails(tenant.OrganizationId, dispatch);
        return inner.TrySaveDispatchAsync(dispatch, cancellationToken);
    }

    public Task<WeeklySummaryLinkTarget?> FindForLinkAsync(
        Guid organizationId,
        Guid userId,
        CancellationToken cancellationToken
    ) => inner.FindForLinkAsync(organizationId, userId, cancellationToken);

    public Task<bool> DisableForLinkAsync(
        Guid organizationId,
        Guid userId,
        DateTimeOffset now,
        CancellationToken cancellationToken
    ) => inner.DisableForLinkAsync(organizationId, userId, now, cancellationToken);
}
