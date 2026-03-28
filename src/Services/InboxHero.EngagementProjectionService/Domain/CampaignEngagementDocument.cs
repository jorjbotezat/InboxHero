namespace InboxHero.EngagementProjectionService.Domain;

public sealed record CampaignEngagementDocument(
    string[] OpenerIds,
    string[] ClickerIds);
