using CompanyScorecard.Domain.Customers;
using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

internal sealed class QuoteConfiguration : IEntityTypeConfiguration<Quote>
{
    /// <summary>Kurum ve yıl içinde sıra benzersiz (BR-16; spec 0006, plan R1).</summary>
    public const string NumberIndexName = "ux_quotes_organization_id_year_sequence";

    public void Configure(EntityTypeBuilder<Quote> builder)
    {
        builder.ToTable("quotes");
        builder.HasKey(q => q.Id);
        builder.Property(q => q.Id).ValueGeneratedNever();
        builder.Property(q => q.Number).HasMaxLength(QuoteNumber.MaxLength).IsRequired();
        builder.Property(q => q.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(q => q.SearchKey).IsRequired();
        builder.Property(q => q.CreatedAt).IsRequired();
        builder.Property(q => q.UpdatedAt).IsRequired();
        builder.Property(q => q.LossReason).HasConversion<string>().HasMaxLength(32);
        builder.Property(q => q.ClosingNote).HasMaxLength(QuoteTransition.NoteMaxLength);

        // İyimser kilit: PostgreSQL sistem sütunu xmin (docs/conventions.md, Eşzamanlılık).
        builder.Property(q => q.Version).IsRowVersion();

        builder
            .HasIndex(q => new
            {
                q.OrganizationId,
                q.Year,
                q.Sequence,
            })
            .IsUnique()
            .HasDatabaseName(NumberIndexName);
        builder.HasIndex(q => new { q.OrganizationId, q.UpdatedAt });
        builder.HasIndex(q => q.CustomerId);
        builder.HasIndex(q => q.AssigneeUserId);

        // Geçerli sürüm göstergesi (spec 0008, plan R2): gönderimle aynı kayıtta ilerler.
        builder.Property(q => q.CurrentRevisionNo).IsRequired();

        builder.Ignore(q => q.CurrentRevision);
        builder.Ignore(q => q.LatestRevision);
        builder.Ignore(q => q.DraftRevision);
        builder.Ignore(q => q.LastSentDate);
        builder
            .HasMany(q => q.Revisions)
            .WithOne()
            .HasForeignKey(r => r.QuoteId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(q => q.Revisions).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(q => q.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        // NO ACTION: kurum silindiğinde zincirleme silme tamamlanır; tek başına müşteri/kullanıcı
        // silinmesi teklifi yetim bırakamaz.
        builder
            .HasOne<Customer>()
            .WithMany()
            .HasForeignKey(q => q.CustomerId)
            .OnDelete(DeleteBehavior.NoAction);
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(q => q.AssigneeUserId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
