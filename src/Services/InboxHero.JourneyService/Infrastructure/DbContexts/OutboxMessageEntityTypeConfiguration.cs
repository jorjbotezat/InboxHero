namespace InboxHero.JourneyService.Infrastructure.DbContexts;

public sealed class OutboxMessageEntityTypeConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder) =>
        new OutboxMessageEntitySqlTypeConfiguration().Configure(builder);
}
