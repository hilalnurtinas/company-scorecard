using CompanyScorecard.Domain.Expenses;
using CompanyScorecard.Domain.Organizations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

/// <summary>
/// "Bu ay atla" kayıtları (spec 0019 Req 7): kural ve ay başına tek satır (<see cref="RecurrencePeriodIndexName"/>).
/// Kural NO ACTION; kurum silmede CASCADE.
/// </summary>
internal sealed class ExpenseRecurrenceSkipConfiguration
    : IEntityTypeConfiguration<ExpenseRecurrenceSkip>
{
    public const string TableName = "expense_recurrence_skips";

    public const string RecurrencePeriodIndexName =
        "ux_expense_recurrence_skips_recurrence_id_period";

    public void Configure(EntityTypeBuilder<ExpenseRecurrenceSkip> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder
            .Property(s => s.Period)
            .HasConversion(PeriodConverter.Instance)
            .HasColumnType("date")
            .IsRequired();
        builder.Property(s => s.SkippedBy).IsRequired();
        builder.Property(s => s.SkippedAt).IsRequired();
        builder
            .HasIndex(s => new { s.RecurrenceId, s.Period })
            .IsUnique()
            .HasDatabaseName(RecurrencePeriodIndexName);
        builder.HasIndex(s => s.OrganizationId);

        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(s => s.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasOne<ExpenseRecurrence>()
            .WithMany()
            .HasForeignKey(s => s.RecurrenceId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
