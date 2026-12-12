using CompanyScorecard.Domain.Organizations;
using CompanyScorecard.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

/// <summary>
/// Kullanıcı davetleri (spec 0024). Bağlantının yalnız SHA-256 özeti (tekil). E-posta tekliği uygulamada denetlenir
/// (bekleyen davet + kullanıcılar; süresi dolmuş davet engellemez); kabulde kullanıcılar tablosunun tekil e-posta
/// indeksi yarışları yakalar. İyimser kilit <c>xmin</c>.
/// </summary>
internal sealed class UserInvitationConfiguration : IEntityTypeConfiguration<UserInvitation>
{
    public const string TokenHashIndexName = "ix_user_invitations_token_hash";

    public void Configure(EntityTypeBuilder<UserInvitation> builder)
    {
        builder.ToTable("user_invitations");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.Email).HasMaxLength(User.EmailMaxLength).IsRequired();
        builder.HasIndex(i => i.Email);
        builder.Property(i => i.FullName).HasMaxLength(User.FullNameMaxLength).IsRequired();
        builder.Property(i => i.Role).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(i => i.TokenHash).HasMaxLength(64).IsFixedLength().IsRequired();
        builder.HasIndex(i => i.TokenHash).IsUnique().HasDatabaseName(TokenHashIndexName);
        builder.Property(i => i.ExpiresAt).IsRequired();
        builder.Property(i => i.CreatedAt).IsRequired();
        builder.Property(i => i.Version).IsRowVersion();
        builder.HasIndex(i => i.OrganizationId);
        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(i => i.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(i => i.InvitedBy)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(i => i.AcceptedUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
