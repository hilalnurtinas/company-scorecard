using CompanyScorecard.Domain.EventLog;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

/// <summary>
/// Olay kaydı tablosu (spec 0007, Req 7). Salt eklemedir: UPDATE/DELETE/TRUNCATE'i veritabanı
/// tetikleyicisi reddeder (<see cref="TableName"/>, migration <c>AddQuoteTransitionsAndEventLog</c>);
/// EF tarafında <c>AppendOnlyGuard</c> (plan R1).
/// </summary>
internal sealed class EventLogEntryConfiguration : IEntityTypeConfiguration<EventLogEntry>
{
    public const string TableName = "event_log";

    public void Configure(EntityTypeBuilder<EventLogEntry> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Sequence).UseIdentityAlwaysColumn();
        builder
            .Property(e => e.EntityType)
            .HasMaxLength(EventLogEntry.EntityTypeMaxLength)
            .IsRequired();
        builder.Property(e => e.Type).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(e => e.FromStatus).HasConversion<string>().HasMaxLength(32);
        builder.Property(e => e.ToStatus).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(e => e.LossReason).HasConversion<string>().HasMaxLength(32);

        // Kazanma olayının ek bilgisi (spec 0011 Req 12): isteğe bağlı sütunlar, yalnız eklendi.
        builder.Property(e => e.JobNumber).HasMaxLength(JobNumber.MaxLength);
        builder.Property(e => e.AllocationTemplate).HasConversion<string>().HasMaxLength(32);
        builder.Property(e => e.OccurredAt).IsRequired();

        builder.HasIndex(e => new
        {
            e.OrganizationId,
            e.EntityType,
            e.EntityId,
            e.Sequence,
        });
        builder.HasIndex(e => e.UserId);

        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(e => e.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        // NO ACTION: olayı yapan kullanıcı tek başına silinemez (olay yetim kalmaz).
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(e => e.UserId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
