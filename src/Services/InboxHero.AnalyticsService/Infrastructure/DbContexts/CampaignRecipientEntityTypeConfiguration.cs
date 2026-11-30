namespace InboxHero.AnalyticsService.Infrastructure.DbContexts;

public sealed class CampaignRecipientEntityTypeConfiguration
    : IEntityTypeConfiguration<CampaignRecipient>
{
    public void Configure(EntityTypeBuilder<CampaignRecipient> builder)
    {
        builder.HasKey(r => r.Id);

        builder.Property(r => r.CampaignId)
            .IsRequired();

        builder.Property(r => r.TenantId)
            .IsRequired();

        builder.Property(r => r.ContactId)
            .IsRequired();

        builder.Property(r => r.ContactContent)
            .IsRequired()
            .HasColumnType("jsonb");

        builder.Property(r => r.CreatedAt)
            .IsRequired();

        builder.HasIndex(r => new { r.TenantId, r.CampaignId });
        builder.HasIndex(r => new { r.TenantId, r.ContactId });
        builder.HasIndex(r => new { r.CampaignId, r.ContactId }).IsUnique();
    }
}
