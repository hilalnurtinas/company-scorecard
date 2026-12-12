using CompanyScorecard.Application.Common.Errors;
using CompanyScorecard.Application.Common.Persistence;
using CompanyScorecard.Domain.Customers;
using CompanyScorecard.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;

namespace CompanyScorecard.Persistence.Repositories;

/// <summary>
/// Müşteri kartları; her sorgu kiracı filtresinden geçer (filtre atlanmaz, ham SQL yok). Sıralama
/// sorguda ICU Türkçe harmanlamasıyla (spec 0005, Risk R1); arama katlanmış <c>search_key</c> üzerinde
/// kaçışlı <c>LIKE</c> (Risk R3).
/// </summary>
internal sealed class CustomerRepository(ScorecardDbContext dbContext) : ICustomerRepository
{
    private const string TurkishCollation = "tr-x-icu";
    private const string LikeEscape = "\\";

    public Task<Customer?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Customers.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<Customer?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.Customers.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<CustomerTitleMatch?> FindByTitleKeyAsync(
        string titleKey,
        CancellationToken cancellationToken
    ) =>
        dbContext
            .Customers.AsNoTracking()
            .Where(c => c.TitleKey == titleKey)
            .Select(c => new CustomerTitleMatch(c.Id, c.Title))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<CustomerPageResult> ListAsync(
        string? foldedSearch,
        int page,
        CancellationToken cancellationToken
    )
    {
        var query = dbContext.Customers.AsNoTracking();
        if (!string.IsNullOrEmpty(foldedSearch))
        {
            var pattern = "%" + EscapeLike(foldedSearch) + "%";
            query = query.Where(c => EF.Functions.Like(c.SearchKey, pattern, LikeEscape));
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(c => EF.Functions.Collate(c.Title, TurkishCollation))
            .ThenBy(c => c.Id)
            .Skip((page - 1) * ICustomerRepository.PageSize)
            .Take(ICustomerRepository.PageSize)
            .ToListAsync(cancellationToken);
        return new CustomerPageResult(items, total);
    }

    public async Task AddAsync(Customer customer, CancellationToken cancellationToken)
    {
        dbContext.Customers.Add(customer);
        await SaveAsync(customer, cancellationToken);
    }

    public async Task<IReadOnlySet<string>> ListTitleKeysAsync(
        CancellationToken cancellationToken
    ) =>
        (
            await dbContext
                .Customers.AsNoTracking()
                .Select(c => c.TitleKey)
                .ToListAsync(cancellationToken)
        ).ToHashSet(StringComparer.Ordinal);

    public async Task<IReadOnlyDictionary<string, CustomerTitleMatch>> ListTitleIndexAsync(
        CancellationToken cancellationToken
    ) =>
        await dbContext
            .Customers.AsNoTracking()
            .ToDictionaryAsync(
                c => c.TitleKey,
                c => new CustomerTitleMatch(c.Id, c.Title),
                StringComparer.Ordinal,
                cancellationToken
            );

    public async Task AddRangeAsync(
        IReadOnlyList<Customer> customers,
        CancellationToken cancellationToken
    )
    {
        dbContext.Customers.AddRange(customers);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (PersistenceErrors.IsDuplicateCustomerTitle(exception))
        {
            foreach (var customer in customers)
            {
                dbContext.Entry(customer).State = EntityState.Detached;
            }

            throw new CustomerTitleTakenException();
        }
    }

    public async Task UpdateAsync(
        Customer customer,
        uint expectedVersion,
        CancellationToken cancellationToken
    )
    {
        dbContext.Entry(customer).Property(c => c.Version).OriginalValue = expectedVersion;
        await SaveAsync(customer, cancellationToken);
    }

    private async Task SaveAsync(Customer customer, CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new CustomerConcurrencyConflictException();
        }
        catch (DbUpdateException exception)
            when (PersistenceErrors.IsDuplicateCustomerTitle(exception))
        {
            // Ön kontrolü birlikte geçen eşzamanlı istek: benzersiz indeks son sözü söyledi.
            dbContext.Entry(customer).State = EntityState.Detached;
            var existing = await FindByTitleKeyAsync(customer.TitleKey, cancellationToken);
            if (existing is null)
            {
                throw;
            }

            throw new DuplicateCustomerTitleException(existing.Id, existing.Title);
        }
    }

    private static string EscapeLike(string text) =>
        text.Replace(LikeEscape, LikeEscape + LikeEscape, StringComparison.Ordinal)
            .Replace("%", LikeEscape + "%", StringComparison.Ordinal)
            .Replace("_", LikeEscape + "_", StringComparison.Ordinal);
}
