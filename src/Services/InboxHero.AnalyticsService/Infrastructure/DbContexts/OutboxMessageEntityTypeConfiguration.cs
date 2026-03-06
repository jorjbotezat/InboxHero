using InboxHero.Shared.Outbox;

namespace InboxHero.AnalyticsService.Infrastructure.DbContexts;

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

        builder.Property(o => o.Error)
            .HasMaxLength(2000);

        // Processor poll: WHERE "Processed" = false ORDER BY "OccurredOn" FOR UPDATE SKIP LOCKED
        builder.HasIndex(o => o.OccurredOn)
            .HasFilter("\"Processed\" = false")
            .HasDatabaseName("IX_OutboxMessages_Unprocessed_OccurredOn");

        // Cleaner purge: WHERE "Processed" = true AND "ProcessedOn" < @cutoff
        builder.HasIndex(o => new { o.Processed, o.ProcessedOn })
            .HasDatabaseName("IX_OutboxMessages_Processed_ProcessedOn");
    }
}
