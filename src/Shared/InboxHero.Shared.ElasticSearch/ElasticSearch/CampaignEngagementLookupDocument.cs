namespace InboxHero.Shared.ElasticSearch;

public sealed record CampaignEngagementLookupDocument(
    [property: JsonPropertyName("sentIds")] string[] SentIds,
    [property: JsonPropertyName("failedIds")] string[] FailedIds,
    [property: JsonPropertyName("openerIds")] string[] OpenerIds,
    [property: JsonPropertyName("clickerIds")] string[] ClickerIds);
