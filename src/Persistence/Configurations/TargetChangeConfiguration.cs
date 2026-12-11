using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Targets;
using CompanyScorecard.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

/// <summary>
/// Hedef tarihçesi (spec 0015 Req 8, BR-11): eski ve yeni değer <c>numeric(18,2)</c> (varsa tam sayı ve 0'dan
/// büyük; ikisi birden boş olamaz), geçmiş ay işareti, değiştiren ve zaman; ekleme sırası
/// (<c>sequence</c>) tarihçeyi oluş sırasıyla dizer. Serbest metin yok. Salt eklemedir: UPDATE ve
/// TRUNCATE'i veritabanı tetikleyicisi reddeder (migration <c>AddTargets</c>), EF tarafında
/// <c>AppendOnlyGuard</c> güncelleme ve silmeyi reddeder. Spec 0018 ile DELETE de veritabanında reddedilir;
/// tek istisna kurum silme yolu <c>purge_organization</c> (ADR-0007, migration <c>AddOrganizationPurge</c>).
/// </summary>
internal sealed class TargetChangeConfiguration : IEntityTypeConfiguration<TargetChange>
{
    public const string TableName = "target_changes";

    public void Configure(EntityTypeBuilder<TargetChange> builder)
    {
        builder.ToTable(TableName, table =>
        {
            table.HasCheckConstraint(
                "ck_target_changes_amounts",
                "(previous_amount IS NOT NULL OR amount IS NOT NULL)"
                    + " AND (previous_amount IS NULL OR (previous_amount = trunc(previous_amount) AND previous_amount > 0))"
                    + " AND (amount IS NULL OR (amount = trunc(amount) AND amount > 0))"
            );
        });
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Sequence).UseIdentityAlwaysColumn();
        builder.Property(c => c.PreviousAmount).HasPrecision(18, 2);
        builder.Property(c => c.Amount).HasPrecision(18, 2);
        builder.Property(c => c.ChangedAt).IsRequired();
        builder.Ignore(c => c.Kind);

        builder.HasIndex(c => new { c.TargetId, c.Sequence });

        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(c => c.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        // NO ACTION: tarihçesi olan hedef tek başına silinemez; kurum silmede ikisi aynı cascade ile gider.
        builder
            .HasOne<Target>()
            .WithMany()
            .HasForeignKey(c => c.TargetId)
            .OnDelete(DeleteBehavior.NoAction);

        // NO ACTION: değiştiren kullanıcı tek başına silinemez.
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(c => c.ChangedBy)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
