namespace InboxHero.EmailSendingService.Actors.Messages;

public sealed record ResumeCampaignProcessing(Guid CampaignId, Guid TenantId);
