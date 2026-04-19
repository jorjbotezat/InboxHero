namespace InboxHero.EngagementProjectionService.Projections;

public sealed record ContactLinkClickDocument(
    Guid TenantId,
    Guid ContactId,
    Guid CampaignId,
    Guid LinkId,
    string Url,
    DateTimeOffset Timestamp);
