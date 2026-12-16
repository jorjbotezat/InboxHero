namespace InboxHero.AnalyticsService.Infrastructure.DbContexts;

public sealed class CampaignSnapshotEntityTypeConfiguration
    : IEntityTypeConfiguration<CampaignSnapshot>
{
    public void Configure(EntityTypeBuilder<CampaignSnapshot> builder)
    {
        builder.HasKey(t => t.Id);

        builder.Property(t => t.CampaignName)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(t => t.FromName)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(t => t.FromEmail)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(t => t.Subject)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(t => t.SegmentName)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(t => t.SegmentId)
            .IsRequired();

        builder.Property(t => t.SegmentCriteriaJson)
            .HasColumnType("jsonb")
            .IsRequired();

        builder.Property(t => t.HtmlTemplate)
            .IsRequired();

        builder.Property(t => t.TemplateId)
            .IsRequired();

        builder.Property(t => t.RecipientCount)
            .IsRequired();

        builder.Property(t => t.RecipientsPersisted)
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(t => t.CreatedAt)
            .IsRequired();

        builder.HasIndex(t => new { t.TenantId, t.CampaignId })
            .IsUnique()
            .HasDatabaseName("IX_CampaignSnapshots_TenantId_CampaignId");
    }
}
