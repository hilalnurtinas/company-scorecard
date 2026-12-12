using CompanyScorecard.Domain.Expenses;
using CompanyScorecard.Domain.Organizations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

/// <summary>
/// Giderler (spec 0019 Req 4): tutar <c>numeric(18,2)</c>, 0'dan büyük ve en çok 2 ondalık
/// (<see cref="AmountCheckName"/>, plan R1); ay tarihten gelir, ay okuması <c>(organization_id, period)</c>
/// indeksindedir (plan R10). Bir kuralın bir ayında tek gider olur (<see cref="RecurrencePeriodIndexName"/>;
/// eşzamanlı ikinci onay 23505 → 409, plan R2). Kategori ve kural NO ACTION. İyimser kilit <c>xmin</c>.
/// </summary>
internal sealed class ExpenseConfiguration : IEntityTypeConfiguration<Expense>
{
    public const string TableName = "expenses";

    public const string AmountCheckName = "ck_expenses_amount_positive_cents";

    public const string RecurrencePeriodIndexName = "ux_expenses_recurrence_id_period";

    /// <summary>Kategori FK'si (migration adlandırması).</summary>
    public const string CategoryForeignKeyName = "fk_expenses_expense_categories_category_id";

    public void Configure(EntityTypeBuilder<Expense> builder)
    {
        builder.ToTable(TableName, table =>
            table.HasCheckConstraint(AmountCheckName, "amount > 0 AND amount = round(amount, 2)")
        );
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Date).IsRequired();
        builder
            .Property(e => e.Period)
            .HasConversion(PeriodConverter.Instance)
            .HasColumnType("date")
            .IsRequired();

        // Para: numeric(18,2), float yok (docs/conventions.md, Para).
        builder.Property(e => e.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(e => e.Description).HasMaxLength(ExpenseDescription.MaxLength);
        builder.Property(e => e.CreatedAt).IsRequired();
        builder.Property(e => e.Version).IsRowVersion();

        builder.HasIndex(e => new
        {
            e.OrganizationId,
            e.Period,
            e.Date,
        });
        builder
            .HasIndex(e => new { e.RecurrenceId, e.Period })
            .IsUnique()
            .HasFilter("recurrence_id IS NOT NULL")
            .HasDatabaseName(RecurrencePeriodIndexName);
        builder.HasIndex(e => e.CategoryId);

        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(e => e.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasOne<ExpenseCategory>()
            .WithMany()
            .HasForeignKey(e => e.CategoryId)
            .HasConstraintName(CategoryForeignKeyName)
            .OnDelete(DeleteBehavior.NoAction);
        builder
            .HasOne<ExpenseRecurrence>()
            .WithMany()
            .HasForeignKey(e => e.RecurrenceId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
