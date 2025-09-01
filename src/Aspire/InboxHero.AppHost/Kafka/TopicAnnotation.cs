namespace InboxHero.AppHost.Kafka;

internal class TopicAnnotation(string topicName, int numPartitions, short replicationFactor) : IResourceAnnotation
{
    internal string TopicName { get; } = topicName;
    internal int NumPartitions { get; } = numPartitions;
    internal short ReplicationFactor { get; } = replicationFactor;
}
