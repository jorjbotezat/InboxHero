using Elastic.Clients.Elasticsearch.IndexManagement;

namespace InboxHero.Shared.ElasticSearch;

public interface IEventIndex
{
    string IndexName { get; }

    Action<CreateIndexRequestDescriptor> Selector { get; }
}

public interface IEventIndexTemplate
{
    string TemplateName { get; }

    Action<PutIndexTemplateRequestDescriptor> Selector { get; }
}
