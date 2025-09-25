using Elastic.Clients.Elasticsearch.IndexManagement;
using Elastic.Clients.Elasticsearch.Mapping;

using InboxHero.Shared.ElasticSearch;

namespace InboxHero.ContactManagementApi.Infrastructure.Elasticsearch;

public class ContactEventIndex : IEventIndex
{
    public const string IndexNameConst = "contacts";
    public string IndexName => IndexNameConst;

    public Action<CreateIndexRequestDescriptor> Selector =>
         c => c
        .Settings(s => s.NumberOfShards(1).NumberOfReplicas(1))
        .Mappings(m => m.Properties<ContactElasticSearchDocument>(p => p
            .Keyword(k => k.TenantId)
            .Keyword(k => k.Id)
            .Text(t => t.Email, new TextProperty
            {
                Fields = new()
                {
                    { "keyword", new KeywordProperty() }
                }
            })
            .Text(t => t.FirstName, new TextProperty
            {
                Fields = new()
                {
                    { "keyword", new KeywordProperty() }
                }
            })
            .Text(t => t.LastName, new TextProperty
            {
                Fields = new()
                {
                    { "keyword", new KeywordProperty() }
                }
            })
            .Date(d => d.CreatedAt)
            .Date(d => d.LastModifiedAt)
        ));
}
