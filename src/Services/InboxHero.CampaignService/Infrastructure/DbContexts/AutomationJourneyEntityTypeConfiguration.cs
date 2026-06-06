using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace InboxHero.CampaignService.Infrastructure.DbContexts;

public sealed class AutomationJourneyEntityTypeConfiguration : IEntityTypeConfiguration<AutomationJourney>
{
    public void Configure(EntityTypeBuilder<AutomationJourney> builder)
    {
        var actionsComparer = new ValueComparer<IReadOnlyCollection<JourneyAction>>(
            (left, right) => left!.SequenceEqual(right!),
            actions => actions.Aggregate(0, (current, action) => HashCode.Combine(current, action.GetHashCode())),
            actions => (IReadOnlyCollection<JourneyAction>)actions.ToList());

        builder.ToTable("AutomationJourneys");

        builder.HasKey(j => new { j.Id, j.TenantId });

        builder.Property(j => j.Name)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(j => j.Status)
            .IsRequired()
            .HasConversion<int>();

        builder.Property(j => j.CreatedAt)
            .IsRequired();

        builder.ComplexProperty(j => j.TriggerDefinition, trigger =>
        {
            trigger.Property(t => t.Type)
                .IsRequired()
                .HasConversion<int>()
                .HasColumnName("TriggerType");

            trigger.Property(t => t.SegmentId)
                .IsRequired()
                .HasColumnName("TriggerSegmentId");
        });

        builder.Property(j => j.Actions)
            .IsRequired()
            .HasConversion(
                actions => JsonSerializer.Serialize(actions, (JsonSerializerOptions?)null),
                json => (IReadOnlyCollection<JourneyAction>)(JsonSerializer.Deserialize<List<JourneyAction>>(json, (JsonSerializerOptions?)null) ?? new List<JourneyAction>()))
            .Metadata.SetValueComparer(actionsComparer);

        builder.HasIndex(j => j.TenantId);
        builder.HasIndex(j => new { j.TenantId, j.Status });
        builder.HasIndex(j => new { j.TenantId, j.CreatedAt });

        builder.Ignore(j => j.DomainEvents);
    }
}
