using Elastic.Clients.Elasticsearch;

namespace InboxHero.EngagementProjectionService.Infrastructure.Elasticsearch;

/// <summary>
/// Thin abstraction over ElasticsearchClient scoped to engagement projection writes.
/// Enables unit testing without requiring the concrete ES transport.
/// </summary>
public interface IEngagementElasticsearchWriter
{
    Task UpdateAsync(IndexName index, Id docId, Action<UpdateRequestDescriptor<object, object>> configure, CancellationToken ct);
    Task IndexAsync(object document, Action<IndexRequestDescriptor<object>> configure, CancellationToken ct);
}
