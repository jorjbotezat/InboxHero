namespace InboxHero.Shared.ElasticSearch;

public static class EngagementRebuildDocumentBuilder
{
    public const string EmailSentEventType = "EmailSent";
    public const string EmailFailedEventType = "EmailFailed";
    public const string EmailOpenedEventType = "EmailOpened";
    public const string LinkClickedEventType = "LinkClicked";

    public static string FormatInteractionId(Guid tenantId, Guid contactId, Guid campaignId) =>
        $"{tenantId:N}:{contactId:N}:{campaignId:N}";

    public static string FormatLinkLookupId(Guid campaignId, Guid linkId) =>
        $"{campaignId:N}:{linkId:N}";

    public static IReadOnlyList<(string Id, EngagementRebuildInteractionDocument Document)> BuildInteractions(
        IReadOnlyCollection<EngagementRebuildEvent> events) =>
        [.. events
            .Where(e => e.EventType == EmailOpenedEventType)
            .GroupBy(e => (e.TenantId, e.ContactId, e.CampaignId))
            .Select(g => (
                Id: FormatInteractionId(g.Key.TenantId, g.Key.ContactId, g.Key.CampaignId),
                Document: new EngagementRebuildInteractionDocument(
                    g.Key.TenantId,
                    g.Key.ContactId,
                    g.Key.CampaignId,
                    g.Count(),
                    g.Max(e => e.Timestamp))))];

    public static IReadOnlyList<(string Id, CampaignEngagementLookupDocument Document)> BuildCampaignLookupDocuments(
        Guid campaignId,
        IReadOnlyCollection<EngagementRebuildEvent> events)
    {
        var campaignDocument = new CampaignEngagementLookupDocument(
            DistinctContactIds(events, EmailSentEventType),
            DistinctContactIds(events, EmailFailedEventType),
            DistinctContactIds(events, EmailOpenedEventType),
            DistinctContactIds(events, LinkClickedEventType));

        var linkDocuments = events
            .Where(e => e.EventType == LinkClickedEventType && e.LinkId.HasValue)
            .GroupBy(e => e.LinkId!.Value)
            .Select(group => (
                Id: FormatLinkLookupId(campaignId, group.Key),
                Document: new CampaignEngagementLookupDocument(
                    [],
                    [],
                    [],
                    [.. group.Select(e => e.ContactId.ToString("D")).Distinct()])));

        return [(campaignId.ToString("N"), campaignDocument), .. linkDocuments];
    }

    public static IReadOnlyList<EngagementRebuildLinkClickDocument> BuildLinkClicks(
        IReadOnlyCollection<EngagementRebuildEvent> events) =>
        [.. events
            .Where(e => e.EventType == LinkClickedEventType)
            .Select(e => new EngagementRebuildLinkClickDocument(
                e.TenantId,
                e.ContactId,
                e.CampaignId,
                e.LinkId,
                e.Url,
                e.Timestamp))];

    private static string[] DistinctContactIds(
        IReadOnlyCollection<EngagementRebuildEvent> events,
        string eventType) =>
        [.. events
            .Where(e => e.EventType == eventType)
            .Select(e => e.ContactId.ToString("D"))
            .Distinct()];
}
