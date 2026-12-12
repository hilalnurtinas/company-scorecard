using System.Net;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Customers;
using CompanyScorecard.Domain.Users;
using CompanyScorecard.TestSupport.Import;
using CompanyScorecard.WebAPI.IntegrationTests.Collections;
using CompanyScorecard.WebAPI.IntegrationTests.Customers;
using CompanyScorecard.WebAPI.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace CompanyScorecard.WebAPI.IntegrationTests.Imports;

/// <summary>
/// Spec 0021 — AC-3, plan R3 (review 1 M-4): doğrulama ile yazma arasındaki unvan yarışı. Depo, unvan
/// anahtarlarını ilk okumada (ya da her okumada) boş döndürecek biçimde sarılır; çakışma böylece
/// <c>SaveChanges</c> anına, unvan dizinine (23505) itilir. Kart ve olay yazılmaz; çakışan satır bulunursa 422,
/// bulunamazsa 409 <c>customer.title_taken</c>.
/// </summary>
[Collection(ApiCollection.Name)]
[Trait("Category", "Integration")]
public sealed class CustomerImportRaceTests(ApiFactory factory)
{
    [Fact]
    public async Task TitleTakenDuringWrite_RowReported_NothingWritten()
    {
        using var raced = Raced(hideAlways: false);
        using var client = raced.CreateClient();
        var (tenant, owner) = await TenantAsync(client, "Yarış Satır");
        _ = await client.CreateCustomerOkAsync(owner, new { title = "Poyraz Elektrik" });

        using var response = await client.ImportAsync(
            owner,
            XlsxBuilder.Build([ImportRequests.Headers, ["Karayel Lojistik"], ["poyraz elektrik"]])
        );

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await response.ReadElementAsync())
            .Errors()
            .ShouldBe(["A3: Bu unvanla bir müşteri zaten var."]);
        (await factory.CustomerCountAsync(tenant)).ShouldBe(1);
        (await factory.ImportEventsAsync(tenant)).ShouldBeEmpty();
    }

    [Fact]
    public async Task TitleTakenDuringWrite_RowNotFound_Conflict_NothingWritten()
    {
        using var raced = Raced(hideAlways: true);
        using var client = raced.CreateClient();
        var (tenant, owner) = await TenantAsync(client, "Yarış Bulunamadı");
        _ = await client.CreateCustomerOkAsync(owner, new { title = "Poyraz Elektrik" });

        using var response = await client.ImportAsync(
            owner,
            XlsxBuilder.Build([ImportRequests.Headers, ["Karayel Lojistik"], ["Poyraz Elektrik"]])
        );

        await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, "customer.title_taken");
        (await factory.CustomerCountAsync(tenant)).ShouldBe(1);
        (await factory.ImportEventsAsync(tenant)).ShouldBeEmpty();
    }

    private async Task<(TestTenant Tenant, string Owner)> TenantAsync(
        HttpClient client,
        string name
    )
    {
        var tenant = await factory.AddTenantAsync(
            $"Aktarım {name} {CustomerRequests.NewToken()}",
            UserRole.Owner
        );
        return (tenant, await client.TokenForAsync(factory, tenant));
    }

    private WebApplicationFactory<Program> Raced(bool hideAlways) =>
        factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                var descriptor = services.Single(d => d.ServiceType == typeof(ICustomerRepository));
                var inner = descriptor.ImplementationType!;
                services.Remove(descriptor);
                services.AddScoped(inner);
                services.AddScoped<ICustomerRepository>(sp => new HidingTitleKeys(
                    (ICustomerRepository)sp.GetRequiredService(inner),
                    hideAlways
                ));
            })
        );

    /// <summary>Unvan anahtarlarını gizleyen sarmalayıcı: ön doğrulama çakışmayı görmez.</summary>
    private sealed class HidingTitleKeys(ICustomerRepository inner, bool hideAlways)
        : ICustomerRepository
    {
        private int reads;

        public Task<Customer?> GetAsync(Guid id, CancellationToken cancellationToken) =>
            inner.GetAsync(id, cancellationToken);

        public Task<Customer?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken) =>
            inner.GetForUpdateAsync(id, cancellationToken);

        public Task<CustomerTitleMatch?> FindByTitleKeyAsync(
            string titleKey,
            CancellationToken cancellationToken
        ) => inner.FindByTitleKeyAsync(titleKey, cancellationToken);

        public Task<CustomerPageResult> ListAsync(
            string? foldedSearch,
            int page,
            CancellationToken cancellationToken
        ) => inner.ListAsync(foldedSearch, page, cancellationToken);

        public Task AddAsync(Customer customer, CancellationToken cancellationToken) =>
            inner.AddAsync(customer, cancellationToken);

        public async Task<IReadOnlySet<string>> ListTitleKeysAsync(
            CancellationToken cancellationToken
        ) =>
            hideAlways || Interlocked.Increment(ref reads) == 1
                ? new HashSet<string>(StringComparer.Ordinal)
                : await inner.ListTitleKeysAsync(cancellationToken);

        public Task<IReadOnlyDictionary<string, CustomerTitleMatch>> ListTitleIndexAsync(
            CancellationToken cancellationToken
        ) => inner.ListTitleIndexAsync(cancellationToken);

        public Task AddRangeAsync(
            IReadOnlyList<Customer> customers,
            CancellationToken cancellationToken
        ) => inner.AddRangeAsync(customers, cancellationToken);

        public Task UpdateAsync(
            Customer customer,
            uint expectedVersion,
            CancellationToken cancellationToken
        ) => inner.UpdateAsync(customer, expectedVersion, cancellationToken);
    }
}
