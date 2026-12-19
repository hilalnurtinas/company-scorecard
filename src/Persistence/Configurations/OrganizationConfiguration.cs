using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Organizations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

internal sealed class OrganizationConfiguration : IEntityTypeConfiguration<Organization>
{
    public void Configure(EntityTypeBuilder<Organization> builder)
    {
        builder.ToTable("organizations");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();
        builder.Property(o => o.Name).HasMaxLength(Organization.NameMaxLength).IsRequired();
        builder.Property(o => o.CreatedAt).IsRequired();
        // Spec 0038, ADR-0012: haftalık özetin penceresi kurum saatine göredir; v1'de ayar ekranı yok.
        builder
            .Property(o => o.TimeZoneId)
            .HasMaxLength(64)
            .IsRequired()
            .HasDefaultValue(OrganizationClock.TimeZoneId);
        builder.Property(o => o.OwnersVersion).IsRequired().HasDefaultValue(0);
        builder.Property(o => o.Version).IsRowVersion();
    }
}
