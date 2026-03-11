namespace InboxHero.EmailSendingService.Events;

public sealed record EmailInProgressEvent(
    Guid CampaignId,
    Guid TenantId,
    Guid ContactId,
    DateTime Timestamp);
