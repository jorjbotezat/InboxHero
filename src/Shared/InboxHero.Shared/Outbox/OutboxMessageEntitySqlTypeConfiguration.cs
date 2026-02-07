using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace InboxHero.Shared.Outbox;

/// <summary>
/// EF Core configuration for <see cref="OutboxMessage"/> in SQL Server-backed contexts.
/// Apply via <c>modelBuilder.ApplyConfiguration(new OutboxMessageEntitySqlTypeConfiguration())</c>.
/// </summary>
public sealed class OutboxMessageEntitySqlTypeConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.HasKey(o => o.Id);

        builder.Property(o => o.Type)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(o => o.Payload)
            .IsRequired();

        builder.Property(o => o.Error)
            .HasMaxLength(2000);

        // Processor poll: WHERE Processed = 0 ORDER BY OccurredOn
        // Filtered covering index — only unprocessed rows, no key lookups.
        builder.HasIndex(o => o.OccurredOn)
            .HasFilter("Processed = 0")
            .HasDatabaseName("IX_OutboxMessages_Unprocessed_OccurredOn")
            .IncludeProperties(o => new { o.Type, o.Payload, o.TenantId, o.Processed, o.ProcessedOn, o.Error, o.RetryCount, o.TimeToLive });

        // Cleaner purge: WHERE Processed = 1 AND ProcessedOn < @cutoff
        builder.HasIndex(o => new { o.Processed, o.ProcessedOn })
            .HasDatabaseName("IX_OutboxMessages_Processed_ProcessedOn");
    }
}
