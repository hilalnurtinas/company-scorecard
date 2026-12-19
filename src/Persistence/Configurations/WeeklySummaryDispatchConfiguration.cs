using CompanyScorecard.Domain.Notifications;
using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

/// <summary>
/// Haftalık özet gönderim kayıtları (spec 0038 Req 12, plan R2): (kurum, hafta pazartesisi, kullanıcı) tekil — ikinci
/// süreç aynı kişiye ikinci e-posta gönderemez. Adres, ad ve içerik sütunu yoktur (KVKK). Kurum ya da kullanıcı
/// silinince kayıt da silinir (ADR-0007: FK CASCADE).
/// </summary>
internal sealed class WeeklySummaryDispatchConfiguration
    : IEntityTypeConfiguration<WeeklySummaryDispatch>
{
    public const string WeekUserIndexName = "ix_weekly_summary_dispatches_organization_week_user";

    public void Configure(EntityTypeBuilder<WeeklySummaryDispatch> builder)
    {
        builder.ToTable("weekly_summary_dispatches");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).ValueGeneratedNever();
        builder.Property(d => d.WeekStart).IsRequired();
        builder.Property(d => d.Attempts).IsRequired();
        builder.Property(d => d.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(d => d.LastAttemptAt).IsRequired();
        builder.Property(d => d.Version).IsRowVersion();
        builder
            .HasIndex(d => new
            {
                d.OrganizationId,
                d.WeekStart,
                d.UserId,
            })
            .IsUnique()
            .HasDatabaseName(WeekUserIndexName);
        builder.HasIndex(d => d.UserId);
        builder.ToTable(t =>
            t.HasCheckConstraint(
                "ck_weekly_summary_dispatches_attempts",
                $"attempts BETWEEN 1 AND {WeeklySummaryDispatch.MaxAttempts}"
            )
        );
        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(d => d.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(d => d.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
