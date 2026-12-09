using CompanyScorecard.Domain.Customers;
using CompanyScorecard.Domain.Organizations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CompanyScorecard.Persistence.Configurations;

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    /// <summary>Aynı unvan yarışında son söz (spec 0005, Risk R2); 23505 bu adla tanınır.</summary>
    public const string TitleKeyIndexName = "ux_customers_organization_id_title_key";

    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("customers");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Title).HasMaxLength(Customer.TitleMaxLength).IsRequired();
        builder.Property(c => c.ContactName).HasMaxLength(Customer.ContactNameMaxLength);
        builder.Property(c => c.Email).HasMaxLength(Customer.EmailMaxLength);
        builder.Property(c => c.Phone).HasMaxLength(Customer.PhoneMaxLength);
        builder.Property(c => c.Tags).HasColumnType("text[]").IsRequired();
        builder.Property(c => c.TitleKey).HasMaxLength(Customer.TitleMaxLength * 2).IsRequired();
        builder.Property(c => c.SearchKey).IsRequired();
        builder.Property(c => c.CreatedAt).IsRequired();
        builder.Property(c => c.UpdatedAt).IsRequired();

        // İyimser kilit: PostgreSQL sistem sütunu xmin (docs/conventions.md, Eşzamanlılık).
        builder.Property(c => c.Version).IsRowVersion();

        builder
            .HasIndex(c => new { c.OrganizationId, c.TitleKey })
            .IsUnique()
            .HasDatabaseName(TitleKeyIndexName);
        builder
            .HasOne<Organization>()
            .WithMany()
            .HasForeignKey(c => c.OrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
