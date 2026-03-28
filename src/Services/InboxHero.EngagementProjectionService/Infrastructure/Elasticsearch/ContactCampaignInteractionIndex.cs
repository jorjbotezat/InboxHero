namespace InboxHero.EngagementProjectionService.Infrastructure.Elasticsearch;

public sealed class ContactCampaignInteractionIndex : IEventIndex
{
    public string IndexName => ResourceNames.ElasticsearchIndex.ContactCampaignInteractions;

    public Action<CreateIndexRequestDescriptor> Selector => s => s
        .Mappings(m => m
            .Properties<ContactCampaignInteractionDocument>(p => p
                .Keyword(k => k.TenantId)
                .Keyword(k => k.ContactId)
                .Keyword(k => k.CampaignId)
                .IntegerNumber(i => i.OpenCount)
                .Date(d => d.LastOpenedAt)
            )
        );
}
