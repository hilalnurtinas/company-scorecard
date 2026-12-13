using CompanyScorecard.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CompanyScorecard.Persistence;

/// <summary>Veritabanı kısıt ihlallerinin tanınması (API hata eşlemesi ve repository ortak kullanır).</summary>
public static class PersistenceErrors
{
    /// <summary>Kurum içi müşteri unvanı benzersiz indeksi ihlali (<c>23505</c>).</summary>
    public static bool IsDuplicateCustomerTitle(DbUpdateException exception) =>
        exception.InnerException
            is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: CustomerConfiguration.TitleKeyIndexName,
            };

    /// <summary>Teklif başına tek açık müşteri bağlantısı indeksi ihlali (<c>23505</c>; spec 0029 Req 3).</summary>
    public static bool IsDuplicateOpenShareLink(DbUpdateException exception) =>
        exception.InnerException
            is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: QuoteShareLinkConfiguration.OpenPerQuoteIndexName,
            };
}
