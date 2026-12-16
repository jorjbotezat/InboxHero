namespace InboxHero.EngagementProjectionService.Infrastructure;

public static class EngagementProjectionConsumerRegistration
{
    public static IServiceCollection AddBatchProjectionConsumers(
        this IServiceCollection services,
        string kafkaConnectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(kafkaConnectionString);

        services.AddSingleton<IHostedService>(sp =>
            new BatchEngagementProjectionConsumer(
                kafkaConnectionString,
                groupId: "engagement-projection-analytics-events",
                topicName: TopicNames.AnalyticsEvents,
                sp.GetRequiredService<ElasticsearchClient>(),
                sp.GetRequiredService<ILogger<BatchEngagementProjectionConsumer>>(),
                sp.GetRequiredService<IProducer<string, string>>()));

        services.AddSingleton<IHostedService>(sp =>
            new BatchEngagementProjectionConsumer(
                kafkaConnectionString,
                groupId: "engagement-projection-email-events",
                topicName: TopicNames.EmailEvents,
                sp.GetRequiredService<ElasticsearchClient>(),
                sp.GetRequiredService<ILogger<BatchEngagementProjectionConsumer>>(),
                sp.GetRequiredService<IProducer<string, string>>()));

        return services;
    }
}
