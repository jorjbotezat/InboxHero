namespace InboxHero.EngagementProjectionService.Infrastructure.Elasticsearch;

public sealed class ContactLinkClickIndex : IEventIndex
{
    public string IndexName => ResourceNames.ElasticsearchIndex.ContactLinkClicks;

    public Action<CreateIndexRequestDescriptor> Selector => s => s
        .Mappings(m => m
            .Properties<ContactLinkClickDocument>(p => p
                .Keyword(k => k.TenantId)
                .Keyword(k => k.ContactId)
                .Keyword(k => k.CampaignId)
                .Keyword(k => k.LinkId)
                .Keyword(k => k.Url)
                .Date(d => d.Timestamp)
            )
        );
}
