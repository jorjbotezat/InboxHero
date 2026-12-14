using Confluent.Kafka;

using Elastic.Clients.Elasticsearch;

using InboxHero.EngagementProjectionService.Infrastructure;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace InboxHero.EngagementProjectionService.Tests;

public sealed class EngagementProjectionConsumerRegistrationTests
{
    [Fact]
    public void AddBatchProjectionConsumers_RegistersBothConsumersRequiringKafkaProducer()
    {
        var services = new ServiceCollection();
        services.AddSingleton(new ElasticsearchClient(new ElasticsearchClientSettings(new Uri("http://localhost:9200"))));
        services.AddSingleton<ILogger<BatchEngagementProjectionConsumer>>(NullLogger<BatchEngagementProjectionConsumer>.Instance);
        services.AddSingleton(Substitute.For<IProducer<string, string>>());

        services.AddBatchProjectionConsumers("localhost:9092");

        using var provider = services.BuildServiceProvider();
        var hostedServices = provider.GetServices<IHostedService>().ToList();

        hostedServices.Should().HaveCount(2);
        hostedServices.Should().AllBeOfType<BatchEngagementProjectionConsumer>();
    }

    [Fact]
    public void AddBatchProjectionConsumers_ThrowsWhenKafkaProducerIsMissing()
    {
        var services = new ServiceCollection();
        services.AddSingleton(new ElasticsearchClient(new ElasticsearchClientSettings(new Uri("http://localhost:9200"))));
        services.AddSingleton<ILogger<BatchEngagementProjectionConsumer>>(NullLogger<BatchEngagementProjectionConsumer>.Instance);

        services.AddBatchProjectionConsumers("localhost:9092");

        using var provider = services.BuildServiceProvider();
        var act = () => provider.GetServices<IHostedService>().ToList();

        act.Should().Throw<InvalidOperationException>();
    }
}
