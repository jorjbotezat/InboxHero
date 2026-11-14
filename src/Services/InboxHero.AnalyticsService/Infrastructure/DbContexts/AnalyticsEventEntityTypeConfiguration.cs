namespace InboxHero.AnalyticsService.Infrastructure.DbContexts;

public sealed class AnalyticsEventEntityTypeConfiguration : IEntityTypeConfiguration<AnalyticsEvent>
{
    public void Configure(EntityTypeBuilder<AnalyticsEvent> builder)
    {
        builder.HasKey(e => e.Id);

        builder.Property(e => e.Id)
            .HasMaxLength(200);

        builder.Property(e => e.EventType)
            .IsRequired()
            .HasMaxLength(200)
            .HasConversion<string>();

        builder.Property(e => e.CampaignId)
            .IsRequired();

        builder.Property(e => e.ContactId)
            .IsRequired();

        builder.Property(e => e.TenantId)
            .IsRequired();

        builder.Property(e => e.Timestamp)
            .IsRequired();

        builder.Property(e => e.Url)
            .HasMaxLength(2048);

        builder.Property(e => e.UserAgent)
            .HasMaxLength(512);

        builder.Property(e => e.IpHash)
            .HasMaxLength(128);

        builder.HasIndex(e => e.CampaignId);
        builder.HasIndex(e => new { e.TenantId, e.ContactId });
        builder.HasIndex(e => new { e.CampaignId, e.EventType });
        builder.HasIndex(e => new { e.CampaignId, e.ContactId, e.EventType });
        builder.HasIndex(e => new { e.CampaignId, e.LinkId, e.EventType });
    }
}
