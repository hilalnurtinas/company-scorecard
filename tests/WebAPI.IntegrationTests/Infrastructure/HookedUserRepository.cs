using System.Collections.Concurrent;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Users;

namespace CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;

/// <summary>
/// Yarış testleri için (review 0024 H-1): bir kurumun etkin sahip sayımı DÖNDÜKTEN sonra, kaydetmeden önce bir kez
/// çalışacak kanca. Kanca yalnız kaydedildiği kurumda ve bir kez çalışır; kaydı olmayan kurumlarda depo aynen davranır.
/// </summary>
public sealed class OwnerCountHooks
{
    private readonly ConcurrentDictionary<Guid, Func<Task>> _afterCount = new();

    public void AfterOwnerCount(Guid organizationId, Func<Task> hook) =>
        _afterCount[organizationId] = hook;

    internal Task FireAsync(Guid? organizationId) =>
        organizationId is { } id && _afterCount.TryRemove(id, out var hook)
            ? hook()
            : Task.CompletedTask;
}

/// <summary>Gerçek kullanıcı deposunu saran, sahip sayımından sonra <see cref="OwnerCountHooks"/> kancasını çağıran depo.</summary>
internal sealed class HookedUserRepository(
    IUserRepository inner,
    ITenantContext tenant,
    OwnerCountHooks hooks
) : IUserRepository
{
    public Task<User?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        inner.GetAsync(id, cancellationToken);

    public Task<IReadOnlyList<User>> ListUsersAsync(CancellationToken cancellationToken) =>
        inner.ListUsersAsync(cancellationToken);

    public Task<IReadOnlyList<UserInvitation>> ListOpenInvitationsAsync(
        CancellationToken cancellationToken
    ) => inner.ListOpenInvitationsAsync(cancellationToken);

    public Task<User?> FindUserAsync(Guid id, CancellationToken cancellationToken) =>
        inner.FindUserAsync(id, cancellationToken);

    public Task<UserInvitation?> FindInvitationAsync(
        Guid id,
        CancellationToken cancellationToken
    ) => inner.FindInvitationAsync(id, cancellationToken);

    public Task<Organization> GetOrganizationAsync(CancellationToken cancellationToken) =>
        inner.GetOrganizationAsync(cancellationToken);

    public async Task<int> CountActiveOwnersAsync(CancellationToken cancellationToken)
    {
        var count = await inner.CountActiveOwnersAsync(cancellationToken);
        await hooks.FireAsync(tenant.OrganizationId);
        return count;
    }

    public void Add(UserInvitation invitation) => inner.Add(invitation);

    public Task SaveAsync(
        CancellationToken cancellationToken,
        params (object Entity, uint Version)[] expectedVersions
    ) => inner.SaveAsync(cancellationToken, expectedVersions);
}
