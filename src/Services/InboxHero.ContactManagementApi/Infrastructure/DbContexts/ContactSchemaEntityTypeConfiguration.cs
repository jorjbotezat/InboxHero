using System.Text.Json;
using InboxHero.ContactManagement.Domain.ContactSchemaAggregate;

namespace InboxHero.ContactManagementApi.Infrastructure.DbContexts;

/// <summary>
/// EF Core Cosmos configuration for ContactSchema.
///
/// FieldDefinitions is a List&lt;FieldDefinition&gt; where FieldDefinition is a readonly record struct.
/// EF Core's OwnsMany requires reference types, so we store FieldDefinitions using a JSON HasConversion.
/// This serialises the collection as a JSON string in the "fieldDefinitions" property of the Cosmos document.
/// If FieldDefinition is later converted to a class, switch to OwnsMany for native nested-document storage.
/// </summary>
public sealed class ContactSchemaEntityTypeConfiguration : IEntityTypeConfiguration<ContactSchema>
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<ContactSchema> builder)
    {
        builder.ToContainer(ResourceNames.CosmosContainer.ContactSchemas);
        builder.HasDefaultTimeToLive(-1);
        builder.HasKey(x => new { x.Id, x.TenantId });
        builder.HasPartitionKey(x => x.TenantId);

        builder.Property(s => s.Id).ToJsonProperty("id");
        builder.Property(s => s.TenantId).ToJsonProperty("tenantId");
        builder.Property(s => s.CreatedAt).ToJsonProperty("createdAt");
        builder.Property(s => s.LastModifiedAt).ToJsonProperty("lastModifiedAt");

        builder.Property(s => s.FieldDefinitions)
            .ToJsonProperty("fieldDefinitions")
            .HasConversion(
                v => JsonSerializer.Serialize(v, SerializerOptions),
                v => JsonSerializer.Deserialize<List<FieldDefinition>>(v, SerializerOptions) ?? new List<FieldDefinition>());
    }
}
