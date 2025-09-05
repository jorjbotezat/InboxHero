using Aspire.Hosting.Lifecycle;

using Confluent.Kafka;
using Confluent.Kafka.Admin;

namespace InboxHero.AppHost.Kafka;

public class KafkaTopicLifecycleHook : IDistributedApplicationLifecycleHook
{
    public async Task AfterResourcesCreatedAsync(DistributedApplicationModel appModel, CancellationToken cancellationToken)
    {
        var topicsPerKafka = GetTopicsPerKafka(appModel);

        await CreateTopicPerKafka(topicsPerKafka, cancellationToken);
    }

    private static async Task CreateTopicPerKafka(Dictionary<KafkaServerResource, Dictionary<string, TopicSpecification>> topicsPerKafka, CancellationToken cancellationToken)
    {
        const int maxRetries = 15;
        const int delayMs = 2000;

        foreach (var kvp in topicsPerKafka)
        {
            var kafkaResource = kvp.Key;
            var topicSpecs = kvp.Value.Values.ToList();

            for (var i = 0; i < maxRetries; i++)
            {
                try
                {
                    var connectionString = await kafkaResource.ConnectionStringExpression.GetValueAsync(cancellationToken);
                    var config = new AdminClientConfig { BootstrapServers = connectionString };
                    using var adminClient = new AdminClientBuilder(config).Build();

                    foreach (var spec in topicSpecs)
                    {
                        try
                        {
                            await adminClient.CreateTopicsAsync([spec]);
                        }
                        catch (CreateTopicsException e) when (e.Results[0].Error.Code == ErrorCode.TopicAlreadyExists)
                        {
                            // The topic is already created.
                        }
                    }

                    // Done for this Kafka server
                    break;
                }
                catch (Exception)
                {
                    if (i == maxRetries - 1) throw;
                    await Task.Delay(delayMs, cancellationToken);
                }
            }
        }
    }

    private static Dictionary<KafkaServerResource, Dictionary<string, TopicSpecification>> GetTopicsPerKafka(DistributedApplicationModel appModel)
    {
        var topicsPerKafka = new Dictionary<KafkaServerResource, Dictionary<string, TopicSpecification>>();

        var kafkaByName = appModel.Resources
            .OfType<KafkaServerResource>()
            .ToDictionary(r => r.Name, r => r, StringComparer.Ordinal);

        foreach (var resource in appModel.Resources)
        {
            var requests = resource.Annotations.OfType<KafkaTopicRequestAnnotation>();
            foreach (var req in requests)
            {
                if (!kafkaByName.TryGetValue(req.KafkaResourceName, out var kafkaResource))
                {
                    // Kafka resource not found; skip
                    continue;
                }

                var spec = new TopicSpecification
                {
                    Name = req.TopicName,
                    NumPartitions = req.NumPartitions,
                    ReplicationFactor = req.ReplicationFactor
                };

                if (!topicsPerKafka.TryGetValue(kafkaResource, out var dict))
                {
                    dict = new Dictionary<string, TopicSpecification>(StringComparer.Ordinal);
                    topicsPerKafka[kafkaResource] = dict;
                }

                dict[spec.Name] = spec; // de-dupe by topic name
            }
        }

        return topicsPerKafka;
    }
}
