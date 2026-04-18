using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InboxHero.Shared.Outbox;

public class OutboxMessageEntityCosmosDbTypeConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.HasKey(c => c.Id);
        builder.HasPartitionKey(c => c.TenantId);

        // Enable per-document TTL on the container (-1 = no blanket expiry; individual documents
        // set their own ttl via OutboxPublisher after they are processed).
        builder.HasDefaultTimeToLive(-1);

        builder.Property(c => c.Id).ToJsonProperty("id");
        builder.Property(c => c.Type).ToJsonProperty("type");
        builder.Property(c => c.Payload).ToJsonProperty("payload");
        builder.Property(c => c.OccurredOn).ToJsonProperty("occurredOn");
        builder.Property(c => c.Processed).ToJsonProperty("processed");
        builder.Property(c => c.ProcessedOn).ToJsonProperty("processedOn");
        builder.Property(c => c.Error).ToJsonProperty("error");
        builder.Property(c => c.RetryCount).ToJsonProperty("retryCount");
        builder.Property(c => c.TenantId).ToJsonProperty("tenantId");
        builder.Ignore(c => c.TimeToLive);
    }
}
