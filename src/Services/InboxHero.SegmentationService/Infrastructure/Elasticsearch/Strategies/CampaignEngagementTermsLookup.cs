namespace InboxHero.SegmentationService.Infrastructure.Elasticsearch.Strategies;

internal static class CampaignEngagementTermsLookup
{
    internal static TermsQuery Build(string docId, string path) => new()
    {
        Field = "id",
        Terms = new TermsQueryField(new TermsLookup
        {
            Index = ResourceNames.ElasticsearchIndex.CampaignEngagements,
            Id = docId,
            Path = path
        })
    };
}
