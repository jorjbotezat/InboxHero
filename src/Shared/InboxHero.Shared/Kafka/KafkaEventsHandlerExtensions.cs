using Confluent.Kafka;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace InboxHero.Shared.Kafka;

public static class KafkaEventsHandlerExtensions
{
    /// <summary>
    /// Registers a <see cref="KafkaEventsHandler"/> for the given topic using the default
    /// <see cref="IConsumer{TKey,TValue}"/> resolved from DI.
    /// </summary>
    /// <remarks>
    /// Uses <see cref="IServiceCollection"/>.Add(<see cref="ServiceDescriptor"/>.Singleton(...)) directly
    /// instead of <c>AddHostedService</c> because <c>AddHostedService</c> calls <c>TryAddEnumerable</c>
    /// which deduplicates by implementation type — silently dropping every handler after
    /// the first when multiple <see cref="KafkaEventsHandler"/> instances are registered.
    /// </remarks>
    public static IServiceCollection AddKafkaEventsHandler(
        this IServiceCollection services,
        string topicName)
    {
        services.Add(ServiceDescriptor.Singleton<IHostedService>(sp =>
            ActivatorUtilities.CreateInstance<KafkaEventsHandler>(sp, topicName)));
        return services;
    }

    /// <summary>
    /// Registers a <see cref="KafkaEventsHandler"/> for the given topic using an explicitly
    /// constructed <see cref="IConsumer{TKey,TValue}"/> built from the provided config.
    /// Use this when a service needs multiple consumers (one per topic) with independent
    /// consumer group offsets.
    /// </summary>
    public static IServiceCollection AddKafkaEventsHandler(
        this IServiceCollection services,
        string bootstrapServers,
        string groupId,
        string topicName,
        AutoOffsetReset autoOffsetReset = AutoOffsetReset.Earliest)
    {
        services.Add(ServiceDescriptor.Singleton(sp =>
        {
            var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
            {
                BootstrapServers = bootstrapServers,
                GroupId = groupId,
                AutoOffsetReset = autoOffsetReset,
                EnableAutoCommit = false,
                BrokerAddressFamily = BrokerAddressFamily.V4
            }).Build();
            return (IHostedService)ActivatorUtilities.CreateInstance<KafkaEventsHandler>(sp, consumer, topicName);
        }));
        return services;
    }
}
