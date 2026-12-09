using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Organizations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

/// <summary>Kurum başına iş sayacı (yılsız; spec 0011 Req 9, plan R6).</summary>
internal sealed class JobCounterConfiguration : IEntityTypeConfiguration<JobCounter>
{
    /// <summary>İlk satır yarışında 23505 bu adla tanınır.</summary>
    public const string KeyName = "pk_job_counters";

    public void Configure(EntityTypeBuilder<JobCounter> builder)
    {
        builder.ToTable("job_counters");
        builder.HasKey(c => c.OrganizationId).HasName(KeyName);
        builder.Property(c => c.Last).IsRequired();
        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(c => c.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
