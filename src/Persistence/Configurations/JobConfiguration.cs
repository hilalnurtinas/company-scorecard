using CompanyScorecard.Domain.Common;
using CompanyScorecard.Domain.Customers;
using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Quotes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CompanyScorecard.Persistence.Configurations;

/// <summary>
/// İşler (spec 0011). Numara kurum içinde benzersiz (<see cref="NumberIndexName"/>, BR-16); bir teklif
/// için en fazla bir iş (<see cref="QuoteIndexName"/>, Req 7): eşzamanlı ikinci kazanmada son söz
/// (plan R6). Para <c>numeric(18,2)</c>; dönem ayın ilk günü olarak <c>date</c>.
/// </summary>
internal sealed class JobConfiguration : IEntityTypeConfiguration<Job>
{
    public const string TableName = "jobs";

    public const string NumberIndexName = "ux_jobs_organization_id_sequence";

    public const string QuoteIndexName = "ux_jobs_quote_id";

    public void Configure(EntityTypeBuilder<Job> builder)
    {
        builder.ToTable(TableName, table =>
        {
            table.HasCheckConstraint("ck_jobs_contract_amount_positive", "contract_amount > 0");
            table.HasCheckConstraint("ck_jobs_installments_positive", "installments > 0");
        });
        builder.HasKey(j => j.Id);
        builder.Property(j => j.Id).ValueGeneratedNever();
        builder.Property(j => j.Number).HasMaxLength(JobNumber.MaxLength).IsRequired();

        // Katlanmış iş numarası (spec 0012, plan R6): mevcut satırlar migration'da doldurulur.
        builder.Property(j => j.SearchKey).HasMaxLength(JobNumber.MaxLength).IsRequired();

        // Para: numeric(18,2), float yok (docs/conventions.md, Para).
        builder.Property(j => j.ContractAmount).HasPrecision(18, 2).IsRequired();
        builder.Property(j => j.WonDate).IsRequired();
        builder.Property(j => j.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(j => j.Template).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(j => j.Installments).IsRequired();
        builder
            .Property(j => j.StartPeriod)
            .HasConversion(PeriodConverter.Instance)
            .HasColumnType("date")
            .IsRequired();
        builder.Property(j => j.CreatedAt).IsRequired();

        builder
            .HasIndex(j => new { j.OrganizationId, j.Sequence })
            .IsUnique()
            .HasDatabaseName(NumberIndexName);
        builder.HasIndex(j => j.QuoteId).IsUnique().HasDatabaseName(QuoteIndexName);
        builder.HasIndex(j => j.CustomerId);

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
        // işi yetim bırakamaz.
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
    }
}

/// <summary>Dönem ↔ ayın ilk günü (<c>date</c>): sıralama ve karşılaştırma veritabanında doğru kalır.</summary>
internal sealed class PeriodConverter : ValueConverter<Period, DateOnly>
{
    public static readonly PeriodConverter Instance = new();

    private PeriodConverter()
        : base(period => period.FirstDay, date => Period.FromDate(date)) { }
}
