using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Organizations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

/// <summary>Gelir planı satırları (spec 0011 Req 7): tutar <c>numeric(18,2)</c>, dönem <c>date</c>.</summary>
internal sealed class RevenueLineConfiguration : IEntityTypeConfiguration<RevenueLine>
{
    public const string TableName = "revenue_lines";

    public void Configure(EntityTypeBuilder<RevenueLine> builder)
    {
        builder.ToTable(TableName, table =>
            table.HasCheckConstraint("ck_revenue_lines_amount_positive", "amount > 0")
        );
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).ValueGeneratedNever();
        builder
            .Property(l => l.Period)
            .HasConversion(PeriodConverter.Instance)
            .HasColumnType("date")
            .IsRequired();

        // Para: numeric(18,2), float yok (docs/conventions.md, Para).
        builder.Property(l => l.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(l => l.Status).HasConversion<string>().HasMaxLength(32).IsRequired();

        builder.HasIndex(l => new { l.JobId, l.Period });
        builder.HasIndex(l => new { l.OrganizationId, l.Period });
        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(l => l.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
