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
/// EF tarafında <c>AppendOnlyGuard</c> (plan R1). Spec 0012 (plan R4): satır olayları için yalnız sütun
/// eklenir ve <c>to_status</c> boş olabilir; teklif olayında dolu kalır (<see cref="QuoteToStatusCheckName"/>).
/// </summary>
internal sealed class EventLogEntryConfiguration : IEntityTypeConfiguration<EventLogEntry>
{
    public const string TableName = "event_log";

    public const string QuoteToStatusCheckName = "ck_event_log_quote_to_status";

    /// <summary>Kullanıcısız olay yalnız müşteri kararıdır; müşteri kararı her zaman kullanıcısızdır (spec 0030 R3).</summary>
    public const string UserOnlyOutsideCustomerDecisionCheckName =
        "ck_event_log_user_unless_customer_decision";

    public void Configure(EntityTypeBuilder<EventLogEntry> builder)
    {
        builder.ToTable(TableName, table =>
        {
            table.HasCheckConstraint(
                QuoteToStatusCheckName,
                $"entity_type <> '{EventLogEntry.QuoteEntityType}' OR to_status IS NOT NULL"
            );
            table.HasCheckConstraint(
                UserOnlyOutsideCustomerDecisionCheckName,
                $"(user_id IS NULL) = (entity_type = '{EventLogEntry.CustomerDecisionEntityType}')"
            );
        });
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Sequence).UseIdentityAlwaysColumn();
        builder
            .Property(e => e.EntityType)
            .HasMaxLength(EventLogEntry.EntityTypeMaxLength)
            .IsRequired();
        builder.Property(e => e.Type).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(e => e.FromStatus).HasConversion<string>().HasMaxLength(32);
        builder.Property(e => e.ToStatus).HasConversion<string>().HasMaxLength(32);
        builder.Property(e => e.FromRole).HasConversion<string>().HasMaxLength(32);
        builder.Property(e => e.ToRole).HasConversion<string>().HasMaxLength(32);
        builder.Property(e => e.LossReason).HasConversion<string>().HasMaxLength(32);

        // Kazanma olayının ek bilgisi (spec 0011 Req 12): isteğe bağlı sütunlar, yalnız eklendi.
        builder.Property(e => e.JobNumber).HasMaxLength(JobNumber.MaxLength);
        builder.Property(e => e.AllocationTemplate).HasConversion<string>().HasMaxLength(32);
        builder.Property(e => e.OccurredAt).IsRequired();

        // Tahsilat ve bölme olaylarının ek bilgisi (spec 0012 Req 12): isteğe bağlı sütunlar, yalnız
        // eklendi. Para numeric(18,2).
        builder.Property(e => e.Amount).HasPrecision(18, 2);
        builder.Property(e => e.RemainingAmount).HasPrecision(18, 2);
        builder
            .Property(e => e.Period)
            .HasConversion(PeriodConverter.Instance)
            .HasColumnType("date");

        // Hedef olayının ek bilgisi (spec 0015 Req 10, plan R4): isteğe bağlı sütunlar, yalnız eklendi. Kapsam
        // tam sayı olarak saklanır (olay kaydına metin sütunu eklenmez).
        builder.Property(e => e.PreviousAmount).HasPrecision(18, 2);
        builder.Property(e => e.TargetScope).HasConversion<int>();

        // Gider olaylarının ek bilgisi (spec 0019 Req 10, plan R4): isteğe bağlı sütunlar, yalnız eklendi.
        // Açıklama sütunu yoktur (KVKK).
        builder.Property(e => e.PreviousDate);
        builder.Property(e => e.CategoryId);
        builder.Property(e => e.ItemCount);

        // İş geçişi olayının ek bilgisi (spec 0031 Req 11, plan R4): eski ve yeni iş durumu tam sayı olarak saklanır
        // (olay kaydına metin sütunu eklenmez; gerekçe yalnız işin kaydında).
        builder.Property(e => e.FromJobStatus).HasConversion<int>();
        builder.Property(e => e.ToJobStatus).HasConversion<int>();

        // Sonlandırma olayının son ayı (spec 0034 Req 7, plan R5): isteğe bağlı sütun, yalnız eklendi; salt ekleme
        // tetikleyicisi değişmez. Silinen satır sayısı ve tutarı mevcut item_count / amount sütunlarında.
        builder
            .Property(e => e.EndPeriod)
            .HasConversion(PeriodConverter.Instance)
            .HasColumnType("date");

        builder.HasIndex(e => new
        {
            e.OrganizationId,
            e.EntityType,
            e.EntityId,
            e.Sequence,
        });
        builder.HasIndex(e => e.UserId);

        // Bölünerek oluşan satırın geçmişi bölme olayını ilgili varlıktan okur.
        builder.HasIndex(e => e.RelatedEntityId);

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
