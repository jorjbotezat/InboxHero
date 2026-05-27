
namespace InboxHero.ContactManagementApi.Infrastructure.Elasticsearch;

public sealed class ContactEventIndex : IEventIndex
{
    public const string IndexNameConst = ResourceNames.ElasticsearchIndex.Contacts;
    public string IndexName => IndexNameConst;

    public Action<CreateIndexRequestDescriptor> Selector =>
         c => c
        .Settings(s => s.NumberOfShards(1).NumberOfReplicas(1))
        .Mappings(m => m.Properties<ContactSearchDocument>(p => p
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
            .Text(t => t.PhoneNumber, new TextProperty
            {
                Fields = new()
                {
                    { "keyword", new KeywordProperty() }
                }
            })
            .Text(t => t.Company, new TextProperty
            {
                Fields = new()
                {
                    { "keyword", new KeywordProperty() }
                }
            })
            .Text(t => t.JobTitle, new TextProperty
            {
                Fields = new()
                {
                    { "keyword", new KeywordProperty() }
                }
            })
            .Object(o => o.CustomFields)
            .Date(d => d.CreatedAt)
            .Date(d => d.LastModifiedAt)
        ));
}
