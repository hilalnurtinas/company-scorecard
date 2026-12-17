using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Customers;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Quotes;
using CompanyScorecard.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CompanyScorecard.Persistence.Configurations;

/// <summary>
/// İşler (spec 0011). Numara kurum içinde benzersiz (<see cref="NumberIndexName"/>, BR-16); bir teklif
/// için en fazla bir iş (<see cref="QuoteIndexName"/>, Req 7): eşzamanlı ikinci kazanmada son söz
/// (plan R6). Para <c>numeric(18,2)</c>; dönem ayın ilk günü olarak <c>date</c>. Spec 0033: aylık bedel yalnız süresiz
/// aylık tekrarlıda dolu ve 0'dan büyük (<see cref="MonthlyAmountCheckName"/>); uzatılacak işler kurum başına AKTİF
/// süresiz işlerin kısmi indeksiyle bulunur (<see cref="OpenEndedIndexName"/>, plan R2). Spec 0034: sonlandırma alanları
/// (son ay, gün, sonlandıran) üçü birlikte, yalnız süresizde ve son ay başlangıçtan önce değil
/// (<see cref="EndedFieldsCheckName"/>); sonlandırılmış iş uzatma indeksinden çıkar. Spec 0036: teklifsiz işte kaynak teklif
/// yok, konu var (<see cref="DirectSubjectCheckName"/>); teklif benzersiz indeksi kalır (PostgreSQL NULL'ları çakıştırmaz).
/// </summary>
internal sealed class JobConfiguration : IEntityTypeConfiguration<Job>
{
    public const string TableName = "jobs";

    public const string NumberIndexName = "ux_jobs_organization_id_sequence";

    public const string QuoteIndexName = "ux_jobs_quote_id";

    /// <summary>
    /// Kurumun AKTİF, sonlandırılmamış süresiz işleri (spec 0033 plan R2; spec 0034 plan R3): uzatma varlık sorgusu.
    /// </summary>
    public const string OpenEndedIndexName = "ix_jobs_organization_id_open_ended_active";

    /// <summary>Süresiz ⇔ aylık bedel dolu; dolu bedel 0'dan büyük (spec 0033 plan R1).</summary>
    public const string MonthlyAmountCheckName = "ck_jobs_monthly_amount";

    /// <summary>Sonlandırma alanları üçü birlikte; yalnız süresizde; son ay ≥ başlangıç (spec 0034 plan R4).</summary>
    public const string EndedFieldsCheckName = "ck_jobs_ended_fields";

    /// <summary>Teklifsiz iş ⇔ konu dolu; dolu konu 1–200 karakter (spec 0036).</summary>
    public const string DirectSubjectCheckName = "ck_jobs_direct_subject";

    /// <summary>Kapalı işin satırı yazılamaz (plan 0031 R2, <c>revenue_lines</c> tetikleyicisi).</summary>
    public const string LineOfClosedJobSqlState = "SCJ01";

    /// <summary>Tahsil bekleyen satırı olan iş tamamlanamaz (plan 0031 R2, <c>jobs</c> tetikleyicisi).</summary>
    public const string OpenLinesSqlState = "SCJ02";

    /// <summary>Kapalı iş değiştirilemez (plan 0031 R2, R3; <c>jobs</c> tetikleyicisi).</summary>
    public const string ClosedJobSqlState = "SCJ03";

    public void Configure(EntityTypeBuilder<Job> builder)
    {
        builder.ToTable(TableName, table =>
        {
            table.HasCheckConstraint("ck_jobs_contract_amount_positive", "contract_amount > 0");
            table.HasCheckConstraint("ck_jobs_installments_positive", "installments > 0");

            // Spec 0031: AKTİF ⇔ kapanış alanları boş; İPTAL ⇔ gerekçe dolu (1–500); TAMAMLANDI ⇔ gerekçe boş.
            table.HasCheckConstraint(
                "ck_jobs_closure_fields",
                "(status = 'Active') = (closed_on IS NULL AND closed_at IS NULL AND closed_by IS NULL)"
                    + " AND (status = 'Active' OR (closed_on IS NOT NULL AND closed_at IS NOT NULL"
                    + " AND closed_by IS NOT NULL))"
            );
            table.HasCheckConstraint(
                "ck_jobs_cancel_reason",
                "(status = 'Cancelled') = (cancel_reason IS NOT NULL)"
                    + " AND (cancel_reason IS NULL OR char_length(cancel_reason) BETWEEN 1 AND 500)"
            );
            table.HasCheckConstraint(
                MonthlyAmountCheckName,
                "(template = 'RecurringOpenEnded') = (monthly_amount IS NOT NULL)"
                    + " AND (monthly_amount IS NULL OR monthly_amount > 0)"
            );
            table.HasCheckConstraint(
                EndedFieldsCheckName,
                "(ended_period IS NULL) = (ended_on IS NULL) AND (ended_period IS NULL) = (ended_by IS NULL)"
                    + " AND (ended_period IS NULL OR (template = 'RecurringOpenEnded'"
                    + " AND ended_period >= start_period))"
            );
            table.HasCheckConstraint(
                DirectSubjectCheckName,
                "(quote_id IS NULL) = (subject IS NOT NULL)"
                    + " AND (subject IS NULL OR char_length(subject) BETWEEN 1 AND 200)"
            );
        });
        builder.HasKey(j => j.Id);
        builder.Property(j => j.Id).ValueGeneratedNever();
        builder.Property(j => j.Number).HasMaxLength(JobNumber.MaxLength).IsRequired();

        // Katlanmış iş numarası (spec 0012, plan R6): mevcut satırlar migration'da doldurulur.
        builder.Property(j => j.SearchKey).HasMaxLength(JobNumber.MaxLength).IsRequired();

        // Para: numeric(18,2), float yok (docs/conventions.md, Para).
        builder.Property(j => j.ContractAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(j => j.MonthlyAmount).HasPrecision(18, 2);
        builder.Property(j => j.WonDate).IsRequired();

        // Teklifsiz işin konusu (spec 0036); tekliften açılan işte boş.
        builder.Property(j => j.Subject).HasMaxLength(Job.SubjectMaxLength);
        builder.Property(j => j.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(j => j.Template).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(j => j.Installments).IsRequired();
        builder
            .Property(j => j.StartPeriod)
            .HasConversion(PeriodConverter.Instance)
            .HasColumnType("date")
            .IsRequired();
        builder.Property(j => j.CreatedAt).IsRequired();

        // Sonlandırma (spec 0034): son ay başlangıç dönemi gibi ayın ilk günü; bir kez yazılır.
        builder
            .Property(j => j.EndedPeriod)
            .HasConversion(PeriodConverter.Instance)
            .HasColumnType("date");
        builder.Property(j => j.EndedOn);

        // Kapanış bilgisi ve gerekçe (spec 0031): bir kez yazılır; kapalı işin UPDATE'ini tetikleyici reddeder.
        builder.Property(j => j.CancelReason).HasMaxLength(Job.CancelReasonMaxLength);

        // İyimser kilit: PostgreSQL sistem sütunu xmin (docs/conventions.md, Eşzamanlılık).
        builder.Property(j => j.Version).IsRowVersion();

        builder
            .HasIndex(j => new { j.OrganizationId, j.Sequence })
            .IsUnique()
            .HasDatabaseName(NumberIndexName);
        builder.HasIndex(j => j.QuoteId).IsUnique().HasDatabaseName(QuoteIndexName);
        builder.HasIndex(j => j.CustomerId);
        builder
            .HasIndex(j => j.OrganizationId, OpenEndedIndexName)
            .HasDatabaseName(OpenEndedIndexName)
            .HasFilter(
                "template = 'RecurringOpenEnded' AND status = 'Active' AND ended_period IS NULL"
            );

        builder
            .HasMany(j => j.Lines)
            .WithOne()
            .HasForeignKey(l => l.JobId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(j => j.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(j => j.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        // NO ACTION: kurum silindiğinde zincirleme silme tamamlanır; tek başına teklif/müşteri silinmesi
        // işi yetim bırakamaz. Teklifsiz işte (spec 0036) kaynak teklif yoktur: isteğe bağlı ilişki.
        builder
            .HasOne<Quote>()
            .WithMany()
            .HasForeignKey(j => j.QuoteId)
            .OnDelete(DeleteBehavior.NoAction);
        builder
            .HasOne<Customer>()
            .WithMany()
            .HasForeignKey(j => j.CustomerId)
            .OnDelete(DeleteBehavior.NoAction);

        // NO ACTION: işi kapatan kullanıcı tek başına silinemez.
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(j => j.ClosedBy)
            .OnDelete(DeleteBehavior.NoAction);

        // NO ACTION: işi sonlandıran kullanıcı tek başına silinemez (spec 0034).
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(j => j.EndedBy)
            .OnDelete(DeleteBehavior.NoAction);
    }
}

/// <summary>Dönem ↔ ayın ilk günü (<c>date</c>): sıralama ve karşılaştırma veritabanında doğru kalır.</summary>
internal sealed class PeriodConverter : ValueConverter<Period, DateOnly>
{
    public static readonly PeriodConverter Instance = new();

    private PeriodConverter()
        : base(period => period.FirstDay, date => Period.FromDate(date)) { }
}
