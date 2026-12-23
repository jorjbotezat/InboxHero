namespace InboxHero.JourneyService.Infrastructure.DbContexts;

public sealed class JourneyEntityTypeConfiguration : IEntityTypeConfiguration<Journey>
{
    public void Configure(EntityTypeBuilder<Journey> builder)
    {
        builder.ToTable("Journeys", tb => tb.IsTemporal(t =>
        {
            t.UseHistoryTable("JourneyHistory");
            t.HasPeriodStart("ValidFrom");
            t.HasPeriodEnd("ValidTo");
        }));

        builder.HasKey(j => new { j.Id, j.TenantId });

        builder.Property(j => j.Name)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(j => j.Description)
            .HasMaxLength(1000);

        builder.Property(j => j.Status)
            .IsRequired()
            .HasConversion<int>();

        builder.Property(j => j.ReEnrollmentPolicy)
            .IsRequired()
            .HasConversion<int>();

        builder.Property(j => j.DraftDefinitionJson)
            .IsRequired();

        builder.Property(j => j.CreatedAt)
            .IsRequired();

        builder.HasIndex(j => new { j.TenantId, j.Status });
        builder.HasIndex(j => new { j.TenantId, j.CreatedAt });

        builder.Ignore(j => j.DomainEvents);
    }
}
