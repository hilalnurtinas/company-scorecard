using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Quotes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

/// <summary>
/// Teklif sürümleri. Gönderilmiş sürüm salt eklemedir (spec 0008 Req 6, plan R1): gönderilmiş satırın
/// UPDATE'ini, her DELETE'i ve TRUNCATE'i veritabanı tetikleyicisi reddeder (<see cref="TableName"/>,
/// migration <c>AddQuoteRevisionChain</c>); EF tarafında <c>AppendOnlyGuard</c>. Sürüm numarası teklif
/// içinde benzersizdir (<see cref="RevisionNoIndexName"/>; eşzamanlı revizyonda son söz, plan R4).
/// </summary>
internal sealed class QuoteRevisionConfiguration : IEntityTypeConfiguration<QuoteRevision>
{
    public const string TableName = "quote_revisions";

    public const string RevisionNoIndexName = "ix_quote_revisions_quote_id_revision_no";

    public void Configure(EntityTypeBuilder<QuoteRevision> builder)
    {
        builder.ToTable(TableName, table =>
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
        builder.Ignore(r => r.IsSent);

        builder
            .HasIndex(r => new { r.QuoteId, r.RevisionNo })
            .IsUnique()
            .HasDatabaseName(RevisionNoIndexName);
        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(r => r.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
