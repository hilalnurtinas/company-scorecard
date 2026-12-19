using CompanyScorecard.Domain.Notifications;
using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

/// <summary>
/// Haftalık özet tercihleri (spec 0038 Req 2, 10): (kurum, kullanıcı) başına tek satır; satır yoksa rol varsayılanı.
/// Kurum ya da kullanıcı silinince satır da silinir (kurum silme yolu, ADR-0007: FK CASCADE).
/// </summary>
internal sealed class WeeklySummaryPreferenceConfiguration
    : IEntityTypeConfiguration<WeeklySummaryPreference>
{
    public void Configure(EntityTypeBuilder<WeeklySummaryPreference> builder)
    {
        builder.ToTable("weekly_summary_preferences");
        builder.HasKey(p => new { p.OrganizationId, p.UserId });
        builder.Property(p => p.Enabled).IsRequired();
        builder.Property(p => p.UpdatedAt).IsRequired();
        builder.HasIndex(p => p.UserId).IsUnique();
        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(p => p.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
