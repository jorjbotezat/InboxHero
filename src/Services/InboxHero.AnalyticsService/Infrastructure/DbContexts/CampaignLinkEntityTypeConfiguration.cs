namespace InboxHero.AnalyticsService.Infrastructure.DbContexts;

public sealed class CampaignLinkEntityTypeConfiguration : IEntityTypeConfiguration<CampaignLink>
{
    public void Configure(EntityTypeBuilder<CampaignLink> builder)
    {
        builder.HasKey(link => new { link.Id, link.TenantId });

        builder.Property(link => link.CampaignId)
            .IsRequired();

        // OriginalUrl is now HttpUrl value object (readonly record struct)
        builder.Property(link => link.OriginalUrl)
            .HasConversion(
                v => v.Value,
                v => new HttpUrl(v))
            .HasColumnName("OriginalUrl")
            .IsRequired()
            .HasMaxLength(2048);

        builder.Property(link => link.Position)
            .IsRequired();

        builder.HasIndex(link => link.TenantId);
        builder.HasIndex(link => new { link.TenantId, link.CampaignId });
        builder.HasIndex(link => new { link.TenantId, link.CampaignId, link.Position })
            .IsUnique();

        builder.Ignore(link => link.DomainEvents);
    }
}
