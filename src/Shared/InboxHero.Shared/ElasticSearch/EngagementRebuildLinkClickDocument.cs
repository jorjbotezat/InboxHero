namespace InboxHero.Shared.ElasticSearch;

public sealed record EngagementRebuildLinkClickDocument(
    [property: JsonPropertyName("tenantId")] Guid TenantId,
    [property: JsonPropertyName("contactId")] Guid ContactId,
    [property: JsonPropertyName("campaignId")] Guid CampaignId,
    [property: JsonPropertyName("linkId")] Guid? LinkId,
    [property: JsonPropertyName("url")] string? Url,
    [property: JsonPropertyName("timestamp")] DateTimeOffset Timestamp);
