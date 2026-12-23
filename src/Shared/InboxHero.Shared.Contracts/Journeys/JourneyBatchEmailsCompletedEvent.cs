namespace InboxHero.Shared.Contracts.Journeys;

public sealed record JourneyBatchEmailsCompletedEvent(
    Guid BatchId,
    Guid JourneyId,
    Guid CampaignId,
    Guid TenantId,
    int TotalRecipients,
    int EmailsSent,
    int EmailsFailed,
    DateTime CompletedAt) : DomainEvent, IRequest;
