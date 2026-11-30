namespace InboxHero.AppHost.Kafka;

internal sealed record KafkaTopicRequestAnnotation(string KafkaResourceName, string TopicName, int NumPartitions, short ReplicationFactor) : IResourceAnnotation
{

}
