namespace InboxHero.AppHost.Kafka;

internal record KafkaTopicRequestAnnotation(string KafkaResourceName, string TopicName, int NumPartitions, short ReplicationFactor) : IResourceAnnotation
{

}
