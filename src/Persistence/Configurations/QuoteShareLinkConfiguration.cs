using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

/// <summary>
/// Müşteri teklif bağlantıları (spec 0029, ADR-0010). Bağlantının yalnız SHA-256 özeti (tekil). Teklif başına tek açık
/// (geri alınmamış) bağlantı kısmi tekil indeksle korunur; eşzamanlı ikinci oluşturma indekse takılır. Kurum ve teklif
/// silinince bağlantılar da silinir (kurum silme yolu, ADR-0007); oluşturan kullanıcıya NO ACTION (kurum silinirken
/// aynı ifadede silinir).
/// </summary>
internal sealed class QuoteShareLinkConfiguration : IEntityTypeConfiguration<QuoteShareLink>
{
    public const string TokenHashIndexName = "ix_quote_share_links_token_hash";
    public const string OpenPerQuoteIndexName = "ix_quote_share_links_open_per_quote";

    public void Configure(EntityTypeBuilder<QuoteShareLink> builder)
    {
        builder.ToTable("quote_share_links");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder.Property(l => l.TokenHash).HasMaxLength(64).IsFixedLength().IsRequired();
        builder.HasIndex(l => l.TokenHash).IsUnique().HasDatabaseName(TokenHashIndexName);
        builder.Property(l => l.RevisionNo).IsRequired();
        builder.Property(l => l.CreatedAt).IsRequired();
        builder.Property(l => l.ExpiresAt).IsRequired();
        builder
            .HasIndex(l => l.QuoteId)
            .IsUnique()
            .HasFilter("revoked_at IS NULL")
            .HasDatabaseName(OpenPerQuoteIndexName);
        builder.HasIndex(l => l.OrganizationId);
        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(l => l.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasOne<Quote>()
            .WithMany()
            .HasForeignKey(l => l.QuoteId)
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(l => l.CreatedBy)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
