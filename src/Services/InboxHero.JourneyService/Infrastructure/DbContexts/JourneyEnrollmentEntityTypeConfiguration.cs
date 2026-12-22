namespace InboxHero.JourneyService.Infrastructure.DbContexts;

public sealed class JourneyEnrollmentEntityTypeConfiguration : IEntityTypeConfiguration<JourneyEnrollment>
{
    public void Configure(EntityTypeBuilder<JourneyEnrollment> builder)
    {
        builder.ToTable("JourneyEnrollments");

        builder.HasKey(e => e.Id);

        builder.Property(e => e.CurrentNodeId)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(e => e.Status)
            .IsRequired()
            .HasConversion<int>();

        builder.Property(e => e.ExitReason)
            .IsRequired()
            .HasConversion<int>();

        builder.Property(e => e.LastError)
            .HasMaxLength(1000);

        builder.Property(e => e.EnrolledAtUtc)
            .IsRequired();

        // Zero-deadlock OnceEver & monotonic run number enforcement
        builder.HasIndex(e => new { e.TenantId, e.JourneyId, e.ContactId, e.EnrollmentNumber })
            .IsUnique()
            .HasDatabaseName("IX_JourneyEnrollments_RunNumber");

        // Prevent concurrent active runs for the same contact in a journey
        builder.HasIndex(e => new { e.TenantId, e.JourneyId, e.ContactId })
            .IsUnique()
            .HasFilter("[Status] IN (0, 1, 2, 3)")
            .HasDatabaseName("IX_JourneyEnrollments_ActiveContact");

        // Due-timer & orphan-lease claim index for WITH (UPDLOCK, ROWLOCK, READPAST)
        builder.HasIndex(e => new { e.Status, e.NextWakeAtUtc, e.LeaseExpiresAtUtc, e.Id })
            .IncludeProperties(e => new { e.TenantId, e.JourneyId, e.JourneyVersionId, e.CurrentNodeId })
            .HasDatabaseName("IX_JourneyEnrollments_WakeClaim");

        builder.HasIndex(e => new { e.TenantId, e.ContactId, e.Status });
        builder.HasIndex(e => new { e.TenantId, e.JourneyId, e.Status });
    }
}
