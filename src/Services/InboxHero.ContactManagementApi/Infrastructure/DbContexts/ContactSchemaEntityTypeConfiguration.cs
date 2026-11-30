namespace InboxHero.ContactManagementApi.Infrastructure.DbContexts;

public sealed class ContactSchemaEntityTypeConfiguration : IEntityTypeConfiguration<ContactSchema>
{
    public void Configure(EntityTypeBuilder<ContactSchema> builder)
    {
        builder.HasDefaultTimeToLive(-1);
        builder.HasKey(x => new { x.Id, x.TenantId });
        builder.HasPartitionKey(x => x.TenantId);

        builder.Property(s => s.Id).ToJsonProperty("id");
        builder.Property(s => s.TenantId).ToJsonProperty("tenantId");
        builder.Property(s => s.CreatedAt).ToJsonProperty("createdAt");
        builder.Property(s => s.LastModifiedAt).ToJsonProperty("lastModifiedAt");

        builder.OwnsMany(s => s.Fields, fb =>
        {
            fb.ToJsonProperty("fields");
            fb.Property(f => f.Name).ToJsonProperty("name");
            fb.Property(f => f.DisplayName).ToJsonProperty("displayName");
            fb.Property(f => f.Type)
                .HasConversion<string>()
                .ToJsonProperty("type");
            fb.Property(f => f.IsRequired).ToJsonProperty("isRequired");
            fb.Property(f => f.ValidationRegex).ToJsonProperty("validationRegex");
            fb.Property(f => f.ErrorMessage).ToJsonProperty("errorMessage");
        });

        builder.Navigation(s => s.Fields)
            .HasField("_fields")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
