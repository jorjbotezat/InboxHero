namespace InboxHero.CampaignService.Infrastructure.DbContexts;

/// <summary>
/// Delegates to the shared <see cref="OutboxMessageEntitySqlTypeConfiguration"/>
/// for schema, indexes, and covering columns.
/// </summary>
public sealed class OutboxMessageEntityTypeConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        new OutboxMessageEntitySqlTypeConfiguration().Configure(builder);
    }
}
