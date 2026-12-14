using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Quotes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

/// <summary>
/// Müşteri kararları (spec 0030). Sürüm başına tek karar tekil <see cref="OnePerRevisionIndexName"/> indeksiyle
/// korunur (eşzamanlı ikinci karar indekse takılır). Salt eklemedir: UPDATE, DELETE ve TRUNCATE'i veritabanı
/// tetikleyicisi reddeder; tek istisna kurum silme yolu <c>purge_organization</c> (ADR-0007). Ekleme öncesi
/// tetikleyici teklifi kilitleyip GÖNDERİLDİ ve geçerli sürüm olduğunu doğrular (plan 0030 R2; migration
/// <c>AddCustomerDecisions</c>). EF tarafında <c>AppendOnlyGuard</c>. Kurum silinince kararlar da silinir; teklif ve
/// bağlantıya NO ACTION (karar yetim kalmaz; kurum silmede aynı ifadede gider).
/// </summary>
internal sealed class CustomerDecisionConfiguration : IEntityTypeConfiguration<CustomerDecision>
{
    public const string TableName = "customer_decisions";

    public const string OnePerRevisionIndexName = "ix_customer_decisions_one_per_revision";

    /// <summary>Ekleme öncesi teklif denetiminin hata kodu (teklif açık değil ya da sürüm değişti).</summary>
    public const string QuoteNotOpenSqlState = "SCQ01";

    public void Configure(EntityTypeBuilder<CustomerDecision> builder)
    {
        builder.ToTable(TableName, table =>
        {
            table.HasCheckConstraint(
                "ck_customer_decisions_name_length",
                $"char_length(name) BETWEEN 1 AND {CustomerDecision.NameMaxLength}"
            );
            table.HasCheckConstraint(
                "ck_customer_decisions_reason_only_on_reject",
                $"reason IS NULL OR kind = '{nameof(CustomerDecisionKind.Rejected)}'"
            );
        });
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.RevisionNo).IsRequired();
        builder.Property(d => d.Kind).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(d => d.Name).HasMaxLength(CustomerDecision.NameMaxLength).IsRequired();
        builder.Property(d => d.Reason).HasMaxLength(CustomerDecision.ReasonMaxLength);
        builder.Property(d => d.DecidedAt).IsRequired();
        builder
            .HasIndex(d => new { d.QuoteId, d.RevisionNo })
            .IsUnique()
            .HasDatabaseName(OnePerRevisionIndexName);
        builder.HasIndex(d => d.OrganizationId);
        builder.HasIndex(d => d.ShareLinkId);
        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(d => d.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasOne<Quote>()
            .WithMany()
            .HasForeignKey(d => d.QuoteId)
            .OnDelete(DeleteBehavior.NoAction);
        builder
            .HasOne<QuoteShareLink>()
            .WithMany()
            .HasForeignKey(d => d.ShareLinkId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
