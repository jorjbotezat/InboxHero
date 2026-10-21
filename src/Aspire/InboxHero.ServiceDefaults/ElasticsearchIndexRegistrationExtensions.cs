using Elastic.Clients.Elasticsearch;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace InboxHero.Shared.ElasticSearch;

public static class ElasticsearchIndexRegistrationExtensions
{
    public static void AddElasticsearchIndexes(this IServiceCollection services, Type assemblyMarker)
    {
        services.Scan(scan =>
            scan.FromAssembliesOf(assemblyMarker)
                .AddClasses(c => c.AssignableTo<IEventIndex>())
                .AsImplementedInterfaces()
                .WithSingletonLifetime()
                .AddClasses(c => c.AssignableTo<IEventIndexTemplate>())
                .AsImplementedInterfaces()
                .WithSingletonLifetime());
    }

    public static async Task EnsureElasticsearchIndexesAsync(this WebApplication app, CancellationToken cancellationToken = default)
    {
        using var scope = app.Services.CreateScope();
        var esClient = scope.ServiceProvider.GetRequiredService<ElasticsearchClient>();

        var templates = scope.ServiceProvider.GetRequiredService<IEnumerable<IEventIndexTemplate>>();
        foreach (var template in templates)
        {
            await esClient.EnsureIndexTemplateExistsAsync(template.TemplateName, template.Selector, cancellationToken);
        }

        var indexes = scope.ServiceProvider.GetRequiredService<IEnumerable<IEventIndex>>();
        foreach (var index in indexes)
        {
            await esClient.EnsureIndexExistsAsync(index.IndexName, index.Selector, cancellationToken);
        }
    }
}
