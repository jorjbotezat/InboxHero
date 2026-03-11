namespace InboxHero.AnalyticsService.Events;

// Local copy — must be in this assembly so RegisterFromAssembly picks it up.
// Type name matches what KafkaEmailEventPublisher publishes via typeof(T).Name.
public sealed record EmailFailedEvent(
    Guid CampaignId,
    Guid TenantId,
    Guid ContactId,
    string Reason,
    DateTime FailedAt) : DomainEvent, IRequest;
