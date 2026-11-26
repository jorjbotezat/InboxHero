using Elastic.Clients.Elasticsearch.IndexManagement;

namespace InboxHero.Shared.ElasticSearch;

public interface IEventIndex
{
    string IndexName { get; }

    Action<CreateIndexRequestDescriptor> Selector { get; }
}
