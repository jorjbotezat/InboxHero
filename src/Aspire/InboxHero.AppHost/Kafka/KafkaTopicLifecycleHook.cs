using Aspire.Hosting.Lifecycle;

using Confluent.Kafka;
using Confluent.Kafka.Admin;

namespace InboxHero.AppHost.Kafka;

public class KafkaTopicLifecycleHook : IDistributedApplicationLifecycleHook
{
    public async Task AfterResourcesCreatedAsync(DistributedApplicationModel appModel, CancellationToken cancellationToken)
    {
        foreach (var kafkaResource in appModel.Resources.OfType<KafkaServerResource>())
        {
            var topicAnnotations = kafkaResource.Annotations.OfType<TopicAnnotation>().ToList();
            if (topicAnnotations.Count == 0)
            {
                continue;
            }

            const int maxRetries = 15;
            const int delayMs = 2000;

            for (var i = 0; i < maxRetries; i++)
            {
                try
                {
                    var connectionString = await kafkaResource.ConnectionStringExpression.GetValueAsync(cancellationToken);
                    var config = new AdminClientConfig { BootstrapServers = connectionString };
                    using var adminClient = new AdminClientBuilder(config).Build();

                    foreach (var topicAnnotation in topicAnnotations)
                    {
                        try
                        {
                            await adminClient.CreateTopicsAsync(
                                [
                                new TopicSpecification
                                    {
                                        Name = topicAnnotation.TopicName,
                                        NumPartitions = topicAnnotation.NumPartitions,
                                        ReplicationFactor = topicAnnotation.ReplicationFactor
                                    }
                                ]);
                        }
                        catch (CreateTopicsException e) when (e.Results[0].Error.Code == ErrorCode.TopicAlreadyExists)
                        {
                            // The topic is already created.
                        }
                    }
                    return;
                }
                catch (Exception)
                {
                    await Task.Delay(delayMs, cancellationToken);
                }
            }
        }
    }
}
