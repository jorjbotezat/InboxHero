using System.Text.Json;

using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InboxHero.SegmentationService.Infrastructure.DbContexts;

public sealed class SegmentEntityTyeConfiguration : IEntityTypeConfiguration<Segment>
{
    private readonly JsonSerializerOptions jsonSerializerOptions = new()
    {
        WriteIndented = true
    };

    public void Configure(EntityTypeBuilder<Segment> builder)
    {
        builder
            .HasKey(x => new { x.Id, x.TenantId });

        builder
            .HasPartitionKey(x => x.TenantId);

        builder
            .Property(s => s.Name)
            .IsRequired()
            .ToJsonProperty("name");

        builder.Property(c => c.Id).ToJsonProperty("id");
        builder.Property(c => c.TenantId).ToJsonProperty("tenantId");

        builder.Property(s => s.Criteria)
           .HasConversion(
             c => JsonSerializer.Serialize(c, jsonSerializerOptions),
             s => JsonSerializer.Deserialize<Criteria>(s, jsonSerializerOptions)!);
    }
}
