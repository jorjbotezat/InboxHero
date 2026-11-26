using Elastic.Clients.Elasticsearch.IndexManagement;

namespace InboxHero.Shared.ElasticSearch;

public interface IEventIndexTemplate
{
    string TemplateName { get; }

    Action<PutIndexTemplateRequestDescriptor> Selector { get; }
}
