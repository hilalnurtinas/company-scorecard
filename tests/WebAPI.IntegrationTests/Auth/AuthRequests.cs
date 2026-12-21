using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using CompanyScorecard.WebAPI.Security;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace CompanyScorecard.WebAPI.IntegrationTests.Auth;

/// <summary>
/// Spec 0039 test yardımcıları. Yenileme cookie'si <c>Secure</c>'dur: istemci HTTPS adresle açılır ve cookie'ler elle
/// taşınır (yanıtın <c>Set-Cookie</c> başlığı okunur, istekte <c>Cookie</c> başlığı yazılır) — böylece başlığın her
/// özniteliği doğrudan denetlenir.
/// </summary>
internal static class AuthRequests
{
    public static HttpClient CreateSecureClient(this WebApplicationFactory<Program> app) =>
        app.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                HandleCookies = false,
                AllowAutoRedirect = false,
            }
        );

    /// <summary>Kendi saatiyle çalışan uygulama (aynı veritabanı): hareketsizlik, mutlak sınır ve tolerans sınırları.</summary>
    public static WebApplicationFactory<Program> WithClock(
        this ApiFactory factory,
        FakeTimeProvider clock
    ) =>
        factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
            })
        );

    public static FakeTimeProvider NewClock(this ApiFactory factory) =>
        new(factory.Clock.GetUtcNow());

    /// <summary>Teste özgü kurum (Sahip) ve Satış kullanıcısı.</summary>
    public static async Task<(TestTenant Owner, TestTenant Sales)> NewTenantAsync(
        this ApiFactory factory,
        string name
    )
    {
        var owner = await factory.AddTenantAsync(
            $"Oturum {name} {Guid.NewGuid():N}",
            UserRole.Owner
        );
        var sales = await factory.AddUserAsync(owner, $"Satış {name}", UserRole.Sales);
        return (owner, sales);
    }

    public static async Task<SignedIn> SignInAsync(
        this HttpClient client,
        ApiFactory factory,
        TestTenant user
    )
    {
        using var response = await client.LoginAsync(user.Email, factory.Password);
        response.EnsureSuccessStatusCode();
        using var json = await response.ReadJsonAsync();
        return new SignedIn(
            json.RootElement.GetProperty("accessToken").GetString()!,
            RefreshCookieValue(response)
                ?? throw new InvalidOperationException("Girişte yenileme cookie'si yok.")
        );
    }

    public static Task<HttpResponseMessage> RefreshAsync(
        this HttpClient client,
        string? cookie,
        string? origin = ApiFactory.AllowedOrigin,
        HttpMethod? method = null,
        object? body = null
    ) => client.SendAuthAsync(method ?? HttpMethod.Post, "/api/auth/refresh", cookie, origin, body);

    public static Task<HttpResponseMessage> LogoutAsync(
        this HttpClient client,
        string? cookie,
        string? origin = ApiFactory.AllowedOrigin,
        HttpMethod? method = null
    ) => client.SendAuthAsync(method ?? HttpMethod.Post, "/api/auth/logout", cookie, origin);

    public static async Task<HttpResponseMessage> SendAuthAsync(
        this HttpClient client,
        HttpMethod method,
        string url,
        string? cookie,
        string? origin,
        object? body = null
    )
    {
        using var request = new HttpRequestMessage(method, url);
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", $"{RefreshCookie.Name}={cookie}");
        }

        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await client.SendAsync(request);
    }

    /// <summary>Yanıttaki yenileme cookie'si başlıkları.</summary>
    public static string[] RefreshSetCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ?
            [
                .. values.Where(v =>
                    v.StartsWith(RefreshCookie.Name + "=", StringComparison.Ordinal)
                ),
            ]
            : [];

    /// <summary>Yanıtın yazdığı yenileme cookie'sinin değeri (silme ya da hiç yoksa <c>null</c>).</summary>
    public static string? RefreshCookieValue(HttpResponseMessage response)
    {
        var header = RefreshSetCookies(response).SingleOrDefault();
        if (header is null)
        {
            return null;
        }

        var value = header[(RefreshCookie.Name.Length + 1)..].Split(';')[0];
        return value.Length == 0 ? null : value;
    }

    public static string Hash(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public static async Task<List<RefreshSession>> SessionsAsync(
        this ApiFactory factory,
        TestTenant user
    )
    {
        List<RefreshSession> sessions = [];
        await factory.WithTenantDbAsync(user, async db =>
            sessions = await db
                .RefreshSessions.AsNoTracking()
                .Where(s => s.UserId == user.UserId)
                .OrderBy(s => s.CreatedAt)
                .ThenBy(s => s.Id)
                .ToListAsync()
        );
        return sessions;
    }

    /// <summary>
    /// Eşzamanlılık testi (plan R1): zincir okunduktan sonra, kullanıcı okunurken ilk <paramref name="participants"/>
    /// istek birbirini bekler; böylece ikisi de döndürmeden önce aynı satırı okur. Sonraki çağrılar beklemez.
    /// </summary>
    public static WebApplicationFactory<Program> WithReadBarrier(
        this ApiFactory factory,
        OnceBarrier barrier
    ) =>
        factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                var store = services.Single(d => d.ServiceType == typeof(IRefreshSessionStore));
                services.Remove(store);
                services.AddScoped<IRefreshSessionStore>(sp => new BarrierRefreshSessionStore(
                    (IRefreshSessionStore)
                        ActivatorUtilities.CreateInstance(sp, store.ImplementationType!),
                    barrier
                ));
            })
        );
}

internal sealed record SignedIn(string AccessToken, string Cookie);

/// <summary>İlk N katılımcıyı birlikte bırakan tek kullanımlık bariyer (en çok 10 sn bekler).</summary>
public sealed class OnceBarrier(int participants)
{
    private readonly TaskCompletionSource _all = new(
        TaskCreationOptions.RunContinuationsAsynchronously
    );
    private int _arrived;

    public int Arrived => Volatile.Read(ref _arrived);

    public Task ArriveAsync()
    {
        var arrived = Interlocked.Increment(ref _arrived);
        if (arrived > participants)
        {
            return Task.CompletedTask;
        }

        if (arrived == participants)
        {
            _all.TrySetResult();
        }

        return _all.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }
}

internal sealed class BarrierRefreshSessionStore(IRefreshSessionStore inner, OnceBarrier barrier)
    : IRefreshSessionStore
{
    public Task AddAsync(RefreshSession session, CancellationToken cancellationToken) =>
        inner.AddAsync(session, cancellationToken);

    public IRefreshSessionScope Open(Guid organizationId) =>
        new Scope(inner.Open(organizationId), barrier);

    private sealed class Scope(IRefreshSessionScope inner, OnceBarrier barrier)
        : IRefreshSessionScope
    {
        public Task<RefreshSession?> FindAsync(Guid chainId, CancellationToken cancellationToken) =>
            inner.FindAsync(chainId, cancellationToken);

        public async Task<UserCredential?> FindUserAsync(
            Guid userId,
            CancellationToken cancellationToken
        )
        {
            await barrier.ArriveAsync();
            return await inner.FindUserAsync(userId, cancellationToken);
        }

        public Task<bool> TrySaveAsync(CancellationToken cancellationToken) =>
            inner.TrySaveAsync(cancellationToken);

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
