namespace InboxHero.CampaignService.Infrastructure.DbContexts;

public sealed class JourneyInstanceEntityTypeConfiguration : IEntityTypeConfiguration<JourneyInstance>
{
    public void Configure(EntityTypeBuilder<JourneyInstance> builder)
    {
        builder.ToTable("JourneyInstances");

        builder.HasKey(ji => new { ji.Id, ji.TenantId });

        builder.Property(ji => ji.JourneyId)
            .IsRequired();

        builder.Property(ji => ji.ContactId)
            .IsRequired();

        builder.Property(ji => ji.ContactEmail)
            .IsRequired()
            .HasMaxLength(320);

        builder.Property(ji => ji.ContactFirstName)
            .HasMaxLength(200);

        builder.Property(ji => ji.ContactLastName)
            .HasMaxLength(200);

        builder.Property(ji => ji.TriggeredBy)
            .IsRequired()
            .HasConversion<int>();

        builder.Property(ji => ji.Status)
            .IsRequired()
            .HasConversion<int>();

        builder.Property(ji => ji.CurrentStep)
            .IsRequired();

        builder.Property(ji => ji.StartedAt)
            .IsRequired();

        builder.Property(ji => ji.CreatedAt)
            .IsRequired();

        builder.HasOne<AutomationJourney>()
            .WithMany()
            .HasForeignKey(ji => new { ji.JourneyId, ji.TenantId })
            .HasPrincipalKey(j => new { j.Id, j.TenantId })
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(ji => ji.TenantId);
        builder.HasIndex(ji => new { ji.TenantId, ji.Status });
        builder.HasIndex(ji => new { ji.TenantId, ji.ContactId });
        builder.HasIndex(ji => new { ji.JourneyId, ji.ContactId })
            .IsUnique();

        builder.Ignore(ji => ji.DomainEvents);
    }
}
