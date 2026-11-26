namespace InboxHero.SegmentationService.Infrastructure.Elasticsearch.Strategies;

public sealed class HasClickedLinkQueryStrategy : ICriteriaQueryStrategy
{
    public CriteriaOperation Operation => CriteriaOperation.HasClickedLink;

    // `field` is intentionally unused: Terms Lookup always targets the `id` field on the contact index.
    public Query BuildQuery(string field, string value)
    {
        var docId = CampaignEngagementValueParser.TryParseCampaignId(value, out var parsed)
            ? parsed
            : value;
        return CampaignEngagementTermsLookup.Build(docId, "clickerIds");
    }
}
