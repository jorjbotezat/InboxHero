using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using InboxHero.ContactManagement.Domain.ContactAggregate;

namespace InboxHero.ContactManagementApi.Infrastructure.DbContexts;

public sealed class ContactEntityTypeConfiguration : IEntityTypeConfiguration<Contact>
{
    public void Configure(EntityTypeBuilder<Contact> builder)
    {
        // Enable per-item TTL on the container (-1 = no blanket expiry).
        builder.HasDefaultTimeToLive(-1);
        builder.HasKey(x => new { x.Id, x.TenantId });

        builder.HasPartitionKey(x => x.TenantId);

        builder.HasAlternateKey(x => new { x.TenantId, x.Email });

        builder.Property(c => c.Email)
          .HasConversion(
              v => v.Value,
              v => new EmailAddress(v));

        builder.Property(c => c.Id).ToJsonProperty("id");
        builder.Property(c => c.TenantId).ToJsonProperty("tenantId");
        builder.Property(c => c.Email).ToJsonProperty("email");
        builder.Property(c => c.FirstName).ToJsonProperty("firstName");
        builder.Property(c => c.LastName).ToJsonProperty("lastName");
        builder.Property(c => c.PhoneNumber).ToJsonProperty("phoneNumber");
        builder.Property(c => c.Company).ToJsonProperty("company");
        builder.Property(c => c.JobTitle).ToJsonProperty("jobTitle");
        builder.Property(c => c.CustomFields)
            .HasConversion(
                v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                v => JsonSerializer.Deserialize<Dictionary<string, string>>(v, (JsonSerializerOptions?)null) ?? new Dictionary<string, string>())
            .ToJsonProperty("customFields");
        builder.Property(c => c.CreatedAt).ToJsonProperty("createdAt");
        builder.Property(c => c.LastModifiedAt).ToJsonProperty("lastModifiedAt");
    }
}
