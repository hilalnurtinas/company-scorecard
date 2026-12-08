using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Quotes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

internal sealed class QuoteCounterConfiguration : IEntityTypeConfiguration<QuoteCounter>
{
    /// <summary>İlk satır yarışında 23505 bu adla tanınır (spec 0006, plan R1).</summary>
    public const string KeyName = "pk_quote_counters";

    public void Configure(EntityTypeBuilder<QuoteCounter> builder)
    {
        builder.ToTable("quote_counters");
        builder.HasKey(c => new { c.OrganizationId, c.Year }).HasName(KeyName);
        builder.Property(c => c.Last).IsRequired();
        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(c => c.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
