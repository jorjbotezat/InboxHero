namespace InboxHero.AnalyticsService.Events;

// Local copy — must be in this assembly so RegisterFromAssembly picks it up.
// Type name matches what KafkaEmailEventPublisher publishes via typeof(T).Name.
public sealed record EmailSentEvent(
    Guid CampaignId,
    Guid TenantId,
    Guid ContactId,
    DateTime SentAt) : DomainEvent, IRequest;
