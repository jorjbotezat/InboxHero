namespace InboxHero.AppHost.Kafka;

public static class KafkaExtensions
{
    public static IResourceBuilder<KafkaServerResource> EnsureTopicExistsAsync(
        this IResourceBuilder<KafkaServerResource> builder,
        string topicName,
        int numPartitions = 1,
        short replicationFactor = 1)
    {
        builder.WithAnnotation(
            new TopicAnnotation(topicName, numPartitions, replicationFactor));

        return builder;
    }
}
