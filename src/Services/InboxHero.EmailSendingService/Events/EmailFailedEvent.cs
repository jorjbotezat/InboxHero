namespace InboxHero.EmailSendingService.Events;

public sealed record EmailFailedEvent(
    Guid CampaignId,
    Guid TenantId,
    Guid ContactId,
    string Email,
    string Reason,
    DateTime FailedAt);
