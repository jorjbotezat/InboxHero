using InboxHero.Shared.Outbox;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InboxHero.ContactManagementApi.Infrastructure.DbContexts;

public class OutboxMessageEntityCosmosDbTypeConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.HasKey(c => c.Id);
        builder.HasPartitionKey(c => c.TenantId);

        builder.Property(c => c.Id).ToJsonProperty("id");
        builder.Property(c => c.Type).ToJsonProperty("type");
        builder.Property(c => c.Payload).ToJsonProperty("payload");
        builder.Property(c => c.OccurredOn).ToJsonProperty("occurredOn");
        builder.Property(c => c.Processed).ToJsonProperty("processed");
        builder.Property(c => c.TenantId).ToJsonProperty("tenantId");
    }
}
