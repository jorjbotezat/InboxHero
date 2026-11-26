namespace InboxHero.EngagementProjectionService.Domain;

public sealed record CampaignEngagementDocument(
    string[] SentIds,
    string[] FailedIds,
    string[] OpenerIds,
    string[] ClickerIds);
