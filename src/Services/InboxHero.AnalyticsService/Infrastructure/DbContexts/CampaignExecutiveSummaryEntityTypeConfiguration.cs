namespace InboxHero.AnalyticsService.Infrastructure.DbContexts;

public sealed class CampaignExecutiveSummaryEntityTypeConfiguration
    : IEntityTypeConfiguration<CampaignExecutiveSummary>
{
    public void Configure(EntityTypeBuilder<CampaignExecutiveSummary> builder)
    {
        builder.HasKey(x => x.Id);

        builder.Property(x => x.CampaignId)
            .IsRequired();

        builder.Property(x => x.TenantId)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.Verdict)
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(x => x.Headline)
            .HasMaxLength(400)
            .IsRequired();

        builder.Property(x => x.Overview)
            .IsRequired();

        builder.Property(x => x.HighlightsJson)
            .HasColumnType("jsonb")
            .IsRequired();

        builder.Property(x => x.LinkTakeawaysJson)
            .HasColumnType("jsonb")
            .IsRequired();

        builder.Property(x => x.RecommendationsJson)
            .HasColumnType("jsonb")
            .IsRequired();

        builder.Property(x => x.MetricsSnapshotJson)
            .HasColumnType("jsonb")
            .IsRequired();

        builder.Property(x => x.ModelId)
            .HasMaxLength(100);

        builder.Property(x => x.FailureReason)
            .HasMaxLength(500);

        builder.Property(x => x.GeneratedAt)
            .IsRequired();

        builder.Property(x => x.UpdatedAt)
            .IsRequired();

        builder.HasIndex(x => new { x.TenantId, x.CampaignId })
            .IsUnique()
            .HasDatabaseName("IX_CampaignExecutiveSummaries_TenantId_CampaignId");
    }
}
