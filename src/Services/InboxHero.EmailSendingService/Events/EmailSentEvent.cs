namespace InboxHero.EmailSendingService.Events;

public sealed record EmailSentEvent(
    Guid CampaignId,
    Guid TenantId,
    Guid ContactId,
    string Email,
    DateTime SentAt);
