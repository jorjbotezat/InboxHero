namespace InboxHero.CampaignService.Infrastructure.DbContexts;

public sealed class OutboxMessageEntityTypeConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.HasKey(o => o.Id);

        builder.Property(o => o.Type)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(o => o.Payload)
            .IsRequired();

        builder.HasIndex(o => new { o.Processed, o.OccurredOn });
        builder.HasIndex(o => o.TenantId);
    }
}
