namespace InboxHero.EmailSendingService.Actors.Messages;

public sealed record EmailSendResult(
    Guid CampaignId,
    Guid TenantId,
    Guid ContactId,
    string Email,
    bool Success,
    string? ErrorMessage = null);
