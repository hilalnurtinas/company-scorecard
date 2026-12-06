using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Application.Common.Security;
using CompanyScorecard.Persistence.Contexts;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CompanyScorecard.WebAPI.IntegrationTests;

/// <summary>
/// Hassas alan 1: repository'ler uygulamanın kendi servis kapsamından, kiracı bağlamı değiştirilerek
/// çözülür. A bağlamında B görünmez; bağlam yoksa hiçbir satır dönmez (fail-closed, ADR-0006).
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class TenantRepositoryIsolationTests(ApiFactory factory)
{
    [Fact]
    public async Task Repositories_TenantAContext_DoNotSeeTenantB()
    {
        var tenant = new FixedTenantContext(factory.TenantA.OrganizationId, factory.TenantA.UserId);
        using var app = WithTenant(tenant);
        await using var scope = app.Services.CreateAsyncScope();
        var organizations = scope.ServiceProvider.GetRequiredService<IOrganizationRepository>();
        var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        var db = scope.ServiceProvider.GetRequiredService<ScorecardDbContext>();

        (await organizations.GetAsync(factory.TenantA.OrganizationId, default)).ShouldNotBeNull();
        (await users.GetAsync(factory.TenantA.UserId, default)).ShouldNotBeNull();
        (await organizations.GetAsync(factory.TenantB.OrganizationId, default)).ShouldBeNull();
        (await users.GetAsync(factory.TenantB.UserId, default)).ShouldBeNull();
        (await db.Organizations.Select(o => o.Id).ToListAsync()).ShouldBe([
            factory.TenantA.OrganizationId,
        ]);
        (await db.Users.Select(u => u.OrganizationId).Distinct().ToListAsync()).ShouldBe([
            factory.TenantA.OrganizationId,
        ]);
    }

    [Fact]
    public async Task Repositories_NoTenantContext_ReturnNothing()
    {
        using var app = WithTenant(new FixedTenantContext(null, null));
        await using var scope = app.Services.CreateAsyncScope();
        var organizations = scope.ServiceProvider.GetRequiredService<IOrganizationRepository>();
        var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        var db = scope.ServiceProvider.GetRequiredService<ScorecardDbContext>();

        foreach (var tenant in new[] { factory.TenantA, factory.TenantB })
        {
            (await organizations.GetAsync(tenant.OrganizationId, default)).ShouldBeNull();
            (await users.GetAsync(tenant.UserId, default)).ShouldBeNull();
        }

        (await db.Organizations.CountAsync()).ShouldBe(0);
        (await db.Users.CountAsync()).ShouldBe(0);
    }

    private WebApplicationFactory<Program> WithTenant(ITenantContext tenant) =>
        factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ITenantContext>();
                services.AddScoped(_ => tenant);
            })
        );

    private sealed record FixedTenantContext(Guid? OrganizationId, Guid? UserId) : ITenantContext;
}
