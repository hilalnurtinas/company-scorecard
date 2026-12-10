using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Targets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

/// <summary>
/// Hedefler (spec 0015): kurum, yıl, kapsam ve sıra benzersizdir (<see cref="PeriodIndexName"/>; aynı dönemin
/// eşzamanlı ilk konmasında son söz, plan R5). Tutar <c>numeric(18,2)</c>, kaldırılmışsa boş; varsa tam sayı
/// ve 0'dan büyük (<see cref="AmountCheckName"/>, plan R1). Roll-up saklanmaz (değişmez 4). İyimser kilit
/// <c>xmin</c>.
/// </summary>
internal sealed class TargetConfiguration : IEntityTypeConfiguration<Target>
{
    public const string TableName = "targets";

    public const string PeriodIndexName = "ux_targets_organization_id_year_scope_index";

    public const string AmountCheckName = "ck_targets_amount_whole_positive";

    public const string IndexCheckName = "ck_targets_index_range";

    public void Configure(EntityTypeBuilder<Target> builder)
    {
        builder.ToTable(TableName, table =>
        {
            table.HasCheckConstraint(
                AmountCheckName,
                "amount IS NULL OR (amount = trunc(amount) AND amount > 0)"
            );
            table.HasCheckConstraint(
                IndexCheckName,
                "(scope = 'Month' AND \"index\" BETWEEN 1 AND 12) OR (scope = 'Quarter' AND \"index\" BETWEEN 1 AND 4)"
            );
        });
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Scope).HasConversion<string>().HasMaxLength(16).IsRequired();

        // Para: numeric(18,2), float yok (docs/conventions.md, Para); kuruşsuz değer CHECK ile.
        builder.Property(t => t.Amount).HasPrecision(18, 2);
        builder.Property(t => t.CreatedAt).IsRequired();

        // İyimser kilit: PostgreSQL sistem sütunu xmin (docs/conventions.md, Eşzamanlılık).
        builder.Property(t => t.Version).IsRowVersion();
        builder.Ignore(t => t.LastPeriod);

        builder
            .HasIndex(t => new
            {
                t.OrganizationId,
                t.Year,
                t.Scope,
                t.Index,
            })
            .IsUnique()
            .HasDatabaseName(PeriodIndexName);

        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(t => t.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
