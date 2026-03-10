namespace InboxHero.EmailSendingService.Actors.Messages;

public sealed record StartCampaignProcessing(Guid CampaignId, Guid TenantId);
