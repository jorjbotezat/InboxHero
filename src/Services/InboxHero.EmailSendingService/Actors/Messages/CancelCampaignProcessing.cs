namespace InboxHero.EmailSendingService.Actors.Messages;

public sealed record CancelCampaignProcessing(Guid CampaignId, Guid TenantId);
