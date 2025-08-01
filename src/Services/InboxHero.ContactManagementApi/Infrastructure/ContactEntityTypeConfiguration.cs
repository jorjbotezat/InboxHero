using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InboxHero.ContactManagementApi.Infrastructure;

public class ContactEntityTypeConfiguration : IEntityTypeConfiguration<Contact>
{
    public void Configure(EntityTypeBuilder<Contact> builder)
    {
        builder.HasKey(x => new { x.Id, x.TenantId });

        builder.HasPartitionKey(x => x.TenantId);

        builder.HasAlternateKey(x => x.Email);

        builder.Property(c => c.Email)
          .HasConversion(
              v => v.Value,
              v => new EmailAddress(v));

        // Ensure other properties are mapped to JSON properties if necessary
        builder.Property(c => c.Id).ToJsonProperty("id");
        builder.Property(c => c.TenantId).ToJsonProperty("tenantId");
        builder.Property(c => c.Email).ToJsonProperty("email");
        builder.Property(c => c.FirstName).ToJsonProperty("firstName");
        builder.Property(c => c.LastName).ToJsonProperty("lastName");
        builder.Property(c => c.CreatedAt).ToJsonProperty("createdAt");
        builder.Property(c => c.LastModifiedAt).ToJsonProperty("lastModifiedAt");
    }
}
