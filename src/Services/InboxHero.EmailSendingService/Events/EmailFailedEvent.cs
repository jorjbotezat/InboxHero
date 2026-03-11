namespace InboxHero.EmailSendingService.Events;

public sealed record EmailFailedEvent(
    Guid CampaignId,
    Guid TenantId,
    Guid ContactId,
    string Reason,
    DateTime FailedAt);
