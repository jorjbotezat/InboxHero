namespace InboxHero.EmailSendingService.Actors.Messages;

public sealed record PauseCampaignProcessing(Guid CampaignId, Guid TenantId);
