using System.Collections.Concurrent;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Quotes;

namespace CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

/// <summary>
/// Yarış testleri için (spec 0029 review 1 M-1): bir kurumda açık bağlantılar okunduktan SONRA, kaydetmeden önce
/// buluşma noktası. Kayıtlı kurumda ilk <c>parties</c> çağrı birbirini bekler (ikisi de aynı açık bağlantıları görmüş
/// olur), sonra birlikte yazar; kaydı olmayan kurumlarda depo aynen davranır.
/// </summary>
public sealed class ShareLinkHooks
{
    private readonly ConcurrentDictionary<Guid, Rendezvous> _afterListOpen = new();

    public void RendezvousAfterListOpen(Guid organizationId, int parties) =>
        _afterListOpen[organizationId] = new Rendezvous(parties);

    internal Task FireAsync(Guid? organizationId) =>
        organizationId is { } id && _afterListOpen.TryGetValue(id, out var rendezvous)
            ? rendezvous.ArriveAsync()
            : Task.CompletedTask;

    private sealed class Rendezvous(int parties)
    {
        private readonly TaskCompletionSource _all = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        private int _arrived;

        public Task ArriveAsync()
        {
            if (Interlocked.Increment(ref _arrived) >= parties)
            {
                _all.TrySetResult();
            }

            // Takılı kalan bir test sonsuza dek beklemesin.
            return _all.Task.WaitAsync(TimeSpan.FromSeconds(15));
        }
    }
}

/// <summary>Gerçek bağlantı deposunu saran, açık bağlantıları okuduktan sonra <see cref="ShareLinkHooks"/> çağıran depo.</summary>
internal sealed class HookedQuoteShareLinkRepository(
    IQuoteShareLinkRepository inner,
    ITenantContext tenant,
    ShareLinkHooks hooks
) : IQuoteShareLinkRepository
{
    public async Task<IReadOnlyList<QuoteShareLink>> ListOpenForQuoteAsync(
        Guid quoteId,
        CancellationToken cancellationToken
    )
    {
        var open = await inner.ListOpenForQuoteAsync(quoteId, cancellationToken);
        await hooks.FireAsync(tenant.OrganizationId);
        return open;
    }

    public Task<QuoteShareLinkView?> FindActiveAsync(
        Guid quoteId,
        DateTimeOffset now,
        CancellationToken cancellationToken
    ) => inner.FindActiveAsync(quoteId, now, cancellationToken);

    public void Add(QuoteShareLink link) => inner.Add(link);

    public Task SaveAsync(CancellationToken cancellationToken) =>
        inner.SaveAsync(cancellationToken);
}
