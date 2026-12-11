using CompanyScorecard.Domain.Expenses;
using CompanyScorecard.Domain.Organizations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

/// <summary>
/// Gider kategorileri (spec 0019 Req 5): kurum ve normal biçimli ad benzersizdir (<see cref="NameIndexName"/>;
/// tr-TR büyük harf, plan R8). Gider ve kural kategoriye NO ACTION ile bağlıdır: kullanılan kategori silinemez,
/// kurum silmede (CASCADE) aynı ifadede birlikte silinir. Varsayılan dört kategori migration'da ve kurum ekleme
/// tetikleyicisinde eklenir (plan R3).
/// </summary>
internal sealed class ExpenseCategoryConfiguration : IEntityTypeConfiguration<ExpenseCategory>
{
    public const string TableName = "expense_categories";

    public const string NameIndexName = "ux_expense_categories_organization_id_normalized_name";

    public void Configure(EntityTypeBuilder<ExpenseCategory> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Name).HasMaxLength(ExpenseCategoryName.MaxLength).IsRequired();
        builder
            .Property(c => c.NormalizedName)
            .HasMaxLength(ExpenseCategoryName.MaxLength * 2)
            .IsRequired();
        builder.Property(c => c.CreatedAt).IsRequired();
        builder
            .HasIndex(c => new { c.OrganizationId, c.NormalizedName })
            .IsUnique()
            .HasDatabaseName(NameIndexName);
        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(c => c.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
