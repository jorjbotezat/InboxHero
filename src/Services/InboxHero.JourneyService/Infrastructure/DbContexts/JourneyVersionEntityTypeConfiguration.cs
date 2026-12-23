namespace InboxHero.JourneyService.Infrastructure.DbContexts;

public sealed class JourneyVersionEntityTypeConfiguration : IEntityTypeConfiguration<JourneyVersion>
{
    public void Configure(EntityTypeBuilder<JourneyVersion> builder)
    {
        builder.ToTable("JourneyVersions");

        builder.HasKey(v => v.Id);

        builder.Property(v => v.TriggerType)
            .IsRequired()
            .HasConversion<int>();

        builder.Property(v => v.EntryNodeId)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(v => v.GraphJson)
            .IsRequired();

        builder.Property(v => v.PublishedAt)
            .IsRequired();

        builder.HasIndex(v => new { v.TenantId, v.JourneyId, v.VersionNumber })
            .IsUnique();
        builder.HasIndex(v => new { v.TenantId, v.TriggerType });
    }
}
