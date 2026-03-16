namespace InboxHero.EmailSendingService.Actors.Messages;

public sealed record EmailSendResult(
    Guid CampaignId,
    Guid TenantId,
    Guid ContactId,
    bool Success,
    string? ErrorMessage = null);
