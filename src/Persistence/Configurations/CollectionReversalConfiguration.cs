using CompanyScorecard.Domain.Jobs;
using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

/// <summary>
/// Tahsilatı geri alma kayıtları (spec 0013 Req 7): gerekçe ve geri alınan not (en çok 500), geri alınan
/// tutar <c>numeric(18,2)</c>, tahsilat tarihi, geri alan ve zaman. Salt eklemedir: UPDATE ve TRUNCATE'i
/// veritabanı tetikleyicisi reddeder (migration <c>AddCollectionReversals</c>), EF tarafında
/// <c>AppendOnlyGuard</c> güncelleme ve silmeyi reddeder. Spec 0018 ile DELETE de veritabanında reddedilir;
/// tek istisna kurum silme yolu <c>purge_organization</c> (ADR-0007, migration <c>AddOrganizationPurge</c>).
/// </summary>
internal sealed class CollectionReversalConfiguration : IEntityTypeConfiguration<CollectionReversal>
{
    public const string TableName = "collection_reversals";

    public void Configure(EntityTypeBuilder<CollectionReversal> builder)
    {
        builder.ToTable(TableName, table =>
            table.HasCheckConstraint("ck_collection_reversals_amount_positive", "amount > 0")
        );
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Reason).HasMaxLength(RevenueLine.ReasonMaxLength).IsRequired();
        builder.Property(r => r.CollectedNote).HasMaxLength(RevenueLine.NoteMaxLength);

        // Para: numeric(18,2), float yok (docs/conventions.md, Para).
        builder.Property(r => r.Amount).HasPrecision(18, 2).IsRequired();
        builder.Property(r => r.CollectedDate).IsRequired();
        builder.Property(r => r.ReversedAt).IsRequired();

        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(r => r.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        // NO ACTION: geri alınmış tahsilatı olan satır tek başına silinemez (kayıt yetim kalmaz); kurum
        // silmede satır ve kayıt aynı cascade ile gider (denetim deyim sonunda).
        builder
            .HasOne<RevenueLine>()
            .WithMany()
            .HasForeignKey(r => r.RevenueLineId)
            .OnDelete(DeleteBehavior.NoAction);

        // NO ACTION: geri alan kullanıcı tek başına silinemez.
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(r => r.ReversedBy)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
