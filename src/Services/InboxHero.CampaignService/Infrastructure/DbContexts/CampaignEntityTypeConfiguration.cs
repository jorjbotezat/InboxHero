namespace InboxHero.CampaignService.Infrastructure.DbContexts;

public sealed class CampaignEntityTypeConfiguration : IEntityTypeConfiguration<Campaign>
{
    public void Configure(EntityTypeBuilder<Campaign> builder)
    {
        builder.HasKey(c => new { c.Id, c.TenantId });

        builder.Property(c => c.Name)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(c => c.FromName)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(c => c.FromEmail)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(c => c.Subject)
            .IsRequired()
            .HasMaxLength(300);

        builder.Property(c => c.Status)
            .IsRequired()
            .HasConversion<int>();

        builder.Property(c => c.Kind)
            .IsRequired()
            .HasConversion<int>()
            .HasDefaultValue(CampaignKind.Broadcast);

        builder.Property(c => c.TemplateId)
            .IsRequired();

        builder.Property(c => c.SegmentId)
            .IsRequired(false);

        builder.Property(c => c.JourneyId)
            .IsRequired(false);

        builder.Property(c => c.CreatedAt)
            .IsRequired();

        // Indexes for common queries
        builder.HasIndex(c => c.TenantId);
        builder.HasIndex(c => new { c.TenantId, c.Status });
        builder.HasIndex(c => new { c.TenantId, c.Kind });
        builder.HasIndex(c => new { c.TenantId, c.JourneyId })
            .HasFilter("[JourneyId] IS NOT NULL");
        builder.HasIndex(c => new { c.TenantId, c.ScheduledAt })
            .HasFilter("[ScheduledAt] IS NOT NULL");
        builder.HasIndex(c => new { c.TenantId, c.CreatedAt });

        // Ignore domain events (handled by interceptor)
        builder.Ignore(c => c.DomainEvents);
    }
}
