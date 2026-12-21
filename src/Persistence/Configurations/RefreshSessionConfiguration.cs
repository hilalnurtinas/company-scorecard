using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

/// <summary>
/// Oturum zincirleri (spec 0039, ADR-0014): zincir başına bir satır; yalnız token özetleri (güncel: tekil, önceki:
/// indeksli). IP, tarayıcı bilgisi ve e-posta sütunu yok (Req 11). Kurum ya da kullanıcı silinince zincir de silinir
/// (kurum silme yolu, ADR-0007: FK CASCADE). Eşzamanlı döndürme iyimser kilitle (<c>xmin</c>) tekildir.
/// </summary>
internal sealed class RefreshSessionConfiguration : IEntityTypeConfiguration<RefreshSession>
{
    public const string TokenHashIndexName = "ix_refresh_sessions_token_hash";

    public void Configure(EntityTypeBuilder<RefreshSession> builder)
    {
        builder.ToTable("refresh_sessions");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder
            .Property(s => s.TokenHash)
            .HasMaxLength(RefreshSession.TokenHashLength)
            .IsFixedLength()
            .IsRequired();
        builder.HasIndex(s => s.TokenHash).IsUnique().HasDatabaseName(TokenHashIndexName);
        builder
            .Property(s => s.PreviousTokenHash)
            .HasMaxLength(RefreshSession.TokenHashLength)
            .IsFixedLength();
        builder.HasIndex(s => s.PreviousTokenHash);
        builder.Property(s => s.SessionVersion).IsRequired();
        builder.Property(s => s.CreatedAt).IsRequired();
        builder.Property(s => s.LastUsedAt).IsRequired();
        builder.Property(s => s.AbsoluteExpiresAt).IsRequired();
        builder.Property(s => s.Version).IsRowVersion();
        builder.Ignore(s => s.IsRevoked);
        builder.Ignore(s => s.CurrentTokenExpiresAt);
        builder.HasIndex(s => s.OrganizationId);
        builder.HasIndex(s => s.UserId);
        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(s => s.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(s => s.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
