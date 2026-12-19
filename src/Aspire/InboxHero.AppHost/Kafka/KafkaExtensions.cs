namespace InboxHero.AppHost.Kafka;

public static class KafkaExtensions
{
    public static IResourceBuilder<TResource> WithKafka<TResource>(
        this IResourceBuilder<TResource> builder,
        IResourceBuilder<KafkaServerResource> kafka,
        params string[] topics)
        where TResource : IResourceWithEnvironment, IResourceWithWaitSupport
    {
        builder
            .WithReference(kafka)
            .WaitFor(kafka);

        foreach (var topic in topics)
        {
            builder.EnsureTopicExists(kafka, topic);
        }

        return builder;
    }

    // New API: request a topic from a resource that references Kafka.
    // Usage: project.WithReference(kafka).EnsureTopicExists(kafka, "topic")
    public static IResourceBuilder<TResource> EnsureTopicExists<TResource>(
        this IResourceBuilder<TResource> builder,
        IResourceBuilder<KafkaServerResource> kafka,
        string topicName,
        int numPartitions = 1,
        short replicationFactor = 1)
        where TResource : IResource
    {
        // Store the Kafka resource name inside the annotation so the lifecycle hook
        // can find the correct Kafka server to create the topic on.
        builder.WithAnnotation(
            new KafkaTopicRequestAnnotation(
                kafka.Resource.Name,
                topicName,
                numPartitions,
                replicationFactor));

        return builder;
    }
}
