namespace InboxHero.Shared.ElasticSearch;

public sealed record EngagementRebuildInteractionDocument(
    [property: JsonPropertyName("tenantId")] Guid TenantId,
    [property: JsonPropertyName("contactId")] Guid ContactId,
    [property: JsonPropertyName("campaignId")] Guid CampaignId,
    [property: JsonPropertyName("openCount")] int OpenCount,
    [property: JsonPropertyName("lastOpenedAt")] DateTimeOffset LastOpenedAt);
