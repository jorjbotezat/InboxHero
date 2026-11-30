namespace InboxHero.EngagementProjectionService.Infrastructure.Elasticsearch;

public sealed class CampaignEngagementIndex : IEventIndex
{
    public string IndexName => ResourceNames.ElasticsearchIndex.CampaignEngagements;

    public Action<CreateIndexRequestDescriptor> Selector => s => s
        .Mappings(m => m
            .Properties<CampaignEngagementDocument>(p => p
                .Keyword(k => k.SentIds)
                .Keyword(k => k.FailedIds)
                .Keyword(k => k.OpenerIds)
                .Keyword(k => k.ClickerIds)
            )
        );
}
