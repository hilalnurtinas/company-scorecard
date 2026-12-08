using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Quotes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

internal sealed class QuoteRevisionConfiguration : IEntityTypeConfiguration<QuoteRevision>
{
    public void Configure(EntityTypeBuilder<QuoteRevision> builder)
    {
        builder.ToTable("quote_revisions", table =>
            table.HasCheckConstraint("ck_quote_revisions_amount_positive", "amount > 0")
        );
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Subject).HasMaxLength(QuoteRevision.SubjectMaxLength).IsRequired();

        // Para: numeric(18,2), float yok (docs/conventions.md, Para).
        builder.Property(r => r.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(r => r.QuoteDate).IsRequired();
        builder.Property(r => r.Note).HasMaxLength(QuoteRevision.NoteMaxLength);
        builder.Property(r => r.CreatedAt).IsRequired();
        builder.Ignore(r => r.Label);

        builder.HasIndex(r => new { r.QuoteId, r.RevisionNo }).IsUnique();
        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(r => r.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
