namespace InboxHero.EngagementProjectionService.Projections;

public sealed record CampaignEngagementDocument(
    string[] OpenerIds,
    string[] ClickerIds);
