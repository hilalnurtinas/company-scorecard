using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

/// <summary>
/// Gelir planı satırları (spec 0011 Req 7): tutar <c>numeric(18,2)</c>, dönem <c>date</c>. Spec 0012:
/// oluşma sırası (<c>sequence</c>, kimlik sütunu), tahsilat alanları — TAHSİL EDİLDİ ⇔ tarih, kaydeden ve
/// kayıt zamanı dolu (<see cref="CollectedFieldsCheckName"/>) — ve iyimser kilit (<c>xmin</c>). Liste ve özet
/// <c>(organization_id, status, period)</c> indeksini kullanır (plan R8).
/// </summary>
internal sealed class RevenueLineConfiguration : IEntityTypeConfiguration<RevenueLine>
{
    public const string TableName = "revenue_lines";

    public const string CollectedFieldsCheckName = "ck_revenue_lines_collected_fields";

    public void Configure(EntityTypeBuilder<RevenueLine> builder)
    {
        builder.ToTable(TableName, table =>
        {
            table.HasCheckConstraint("ck_revenue_lines_amount_positive", "amount > 0");
            table.HasCheckConstraint(
                CollectedFieldsCheckName,
                "(status = 'Collected') = (collected_date IS NOT NULL AND collected_by IS NOT NULL"
                    + " AND collected_at IS NOT NULL)"
            );
        });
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

        // Oluşma sırası: veritabanı üretir (mevcut satırlar migration'da dönem, kimlik sırasıyla).
        builder.Property(l => l.Sequence).UseIdentityAlwaysColumn();
        builder.Property(l => l.CollectedNote).HasMaxLength(RevenueLine.NoteMaxLength);

        // İyimser kilit: PostgreSQL sistem sütunu xmin (docs/conventions.md, Eşzamanlılık).
        builder.Property(l => l.Version).IsRowVersion();

        builder.HasIndex(l => new { l.JobId, l.Period });
        builder.HasIndex(l => new { l.OrganizationId, l.Period });
        builder.HasIndex(l => new
        {
            l.OrganizationId,
            l.Status,
            l.Period,
        });
        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(l => l.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        // NO ACTION: tahsilatı kaydeden kullanıcı tek başına silinemez.
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(l => l.CollectedBy)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
