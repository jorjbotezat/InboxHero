namespace InboxHero.JourneyService.Infrastructure.DbContexts;

public sealed class JourneyStepExecutionEntityTypeConfiguration : IEntityTypeConfiguration<JourneyStepExecution>
{
    public void Configure(EntityTypeBuilder<JourneyStepExecution> builder)
    {
        builder.ToTable("JourneyStepExecutions");

        builder.HasKey(s => s.Id);

        builder.Property(s => s.NodeId)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(s => s.NodeType)
            .IsRequired()
            .HasConversion<int>();

        builder.Property(s => s.Outcome)
            .IsRequired()
            .HasConversion<int>();

        builder.Property(s => s.OccurredAtUtc)
            .IsRequired();

        // Idempotency constraint preventing duplicate email queuing on retries/recovery
        builder.HasIndex(s => new { s.EnrollmentId, s.NodeId, s.Outcome })
            .IsUnique()
            .HasDatabaseName("IX_JourneyStepExecutions_Idempotency");

        builder.HasIndex(s => new { s.TenantId, s.JourneyId, s.NodeId, s.Outcome });
    }
}
