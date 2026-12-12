using CompanyScorecard.Domain.Expenses;
using CompanyScorecard.Domain.Organizations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

/// <summary>
/// Aylık tekrar kuralları (spec 0019 Req 6, 8): tutar <c>numeric(18,2)</c> (<see cref="AmountCheckName"/>), gün
/// 1–31, bitiş ayı başlangıçtan önce değil (<see cref="PeriodCheckName"/>). Öneri saklanmaz. Kural silinmez;
/// kurum silmede CASCADE. İyimser kilit <c>xmin</c>.
/// </summary>
internal sealed class ExpenseRecurrenceConfiguration : IEntityTypeConfiguration<ExpenseRecurrence>
{
    public const string TableName = "expense_recurrences";

    public const string AmountCheckName = "ck_expense_recurrences_amount_positive_cents";

    public const string DayCheckName = "ck_expense_recurrences_day_of_month";

    public const string PeriodCheckName = "ck_expense_recurrences_end_after_start";

    /// <summary>Kategori FK'si (migration adlandırması).</summary>
    public const string CategoryForeignKeyName =
        "fk_expense_recurrences_expense_categories_category_id";

    public void Configure(EntityTypeBuilder<ExpenseRecurrence> builder)
    {
        builder.ToTable(TableName, table =>
        {
            table.HasCheckConstraint(AmountCheckName, "amount > 0 AND amount = round(amount, 2)");
            table.HasCheckConstraint(DayCheckName, "day_of_month BETWEEN 1 AND 31");
            table.HasCheckConstraint(
                PeriodCheckName,
                "end_period IS NULL OR end_period >= start_period"
            );
        });
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(r => r.Description).HasMaxLength(ExpenseDescription.MaxLength);
        builder.Property(r => r.DayOfMonth).IsRequired();
        builder
            .Property(r => r.StartPeriod)
            .HasConversion(PeriodConverter.Instance)
            .HasColumnType("date")
            .IsRequired();
        builder
            .Property(r => r.EndPeriod)
            .HasConversion(PeriodConverter.Instance)
            .HasColumnType("date");
        builder.Property(r => r.CreatedAt).IsRequired();
        builder.Property(r => r.Version).IsRowVersion();
        builder.HasIndex(r => r.OrganizationId);
        builder.HasIndex(r => r.CategoryId);

        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(r => r.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasOne<ExpenseCategory>()
            .WithMany()
            .HasForeignKey(r => r.CategoryId)
            .HasConstraintName(CategoryForeignKeyName)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
