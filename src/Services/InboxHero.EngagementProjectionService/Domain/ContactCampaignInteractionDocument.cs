namespace InboxHero.EngagementProjectionService.Domain;

public sealed record ContactCampaignInteractionDocument(
    Guid TenantId,
    Guid ContactId,
    Guid CampaignId,
    int OpenCount,
    DateTimeOffset LastOpenedAt);
