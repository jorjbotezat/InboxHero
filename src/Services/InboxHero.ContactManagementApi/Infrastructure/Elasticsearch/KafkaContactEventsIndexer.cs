namespace InboxHero.ContactManagementApi.Infrastructure.Elasticsearch;

public sealed class KafkaContactEventsIndexer(
    ILogger<KafkaContactEventsIndexer> logger,
    ElasticsearchClient esClient,
    IConsumer<string, string> consumer) : BackgroundService
{
    private const string TopicName = "contact-events";
    private const string IndexName = "contact";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await EnsureIndexExists(stoppingToken);

        await ConsumeMessages(stoppingToken);
    }

    private async Task ConsumeMessages(CancellationToken stoppingToken)
    {
        consumer.Subscribe(TopicName);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                ConsumeResult<string, string>? cr;
                try
                {
                    cr = consumer.Consume(stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                if (cr is null || cr.IsPartitionEOF)
                {
                    continue;
                }

                await HandleMessageAsync(cr, stoppingToken);
            }
        }
        finally
        {
            consumer.Close();
        }
    }

    private async Task HandleMessageAsync(ConsumeResult<string, string> cr, CancellationToken stoppingToken)
    {
        var value = cr.Message.Value;

        if (string.IsNullOrWhiteSpace(value))
        {
            consumer.Commit(cr);
            return;
        }

        try
        {
            var envelope = JsonSerializer.Deserialize<OutboxMessage>(value, JsonOptions)
                ?? throw new InvalidOperationException("Null deserialized envelope.");

            if (string.IsNullOrWhiteSpace(envelope.Payload) || string.IsNullOrWhiteSpace(envelope.Type))
            {
                consumer.Commit(cr);
                return;
            }

            if (!TryGetContactPayload(envelope, out var payload))
            {
                consumer.Commit(cr);
                return;
            }

            switch (envelope.Type)
            {
                case nameof(ContactDeletedDomainEvent):
                    {
                        await DeleteContact(payload!, stoppingToken);
                        break;
                    }
                case nameof(ContactCreatedDomainEvent):
                case nameof(ContactUpdatedDomainEvent):
                    {
                        await UpsertContact(payload!, stoppingToken);
                        break;
                    }
                default:
                    {
                        logger.LogWarning("Unknown outbox event type '{Type}'. Skipping.", envelope.Type);
                        break;
                    }
            }

            consumer.Commit(cr);
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "Failed to process Kafka message. Partition={Partition}, Offset={Offset}",
                cr.Partition, cr.Offset);
        }
    }

    private async Task UpsertContact(ContactEventPayload payload, CancellationToken stoppingToken)
    {
        var indexResponse = await esClient.IndexAsync(
            payload.Contact,
            i => i.Index(IndexName).Id(payload.ElastisearchId),
            stoppingToken);

        if (!indexResponse.IsValidResponse)
        {
            throw new Exception(indexResponse.DebugInformation);
        }

        logger.LogInformation(
            "Upserted contact into index. ContactId={ContactId}, TenantId={TenantId}",
            payload.Contact.Id, payload.Contact.TenantId);
    }

    private async Task DeleteContact(ContactEventPayload payload, CancellationToken stoppingToken)
    {
        var deleteResponse = await esClient.DeleteAsync<ContactElasticSearchDocument>(
            payload.ElastisearchId,
            d => d.Index(IndexName),
            stoppingToken);

        if (deleteResponse.Result == Result.NotFound)
        {
            logger.LogInformation(
                "Contact already absent in index (idempotent delete). ContactId={ContactId}, TenantId={TenantId}",
                payload.Contact.Id, payload.Contact.TenantId);
            return;
        }

        if (!deleteResponse.IsValidResponse)
        {
            throw new Exception(deleteResponse.DebugInformation);
        }

        logger.LogInformation(
            "Deleted contact from index. ContactId={ContactId}, TenantId={TenantId}",
            payload.Contact.Id, payload.Contact.TenantId);
    }

    private async Task EnsureIndexExists(CancellationToken stoppingToken)
    {
        try
        {
            var exists = await esClient.Indices.ExistsAsync(IndexName, stoppingToken);
            if (!exists.Exists)
            {
                await esClient.Indices.CreateAsync(IndexName, c => c.AddAlias(IndexName), stoppingToken);
                logger.LogInformation("Created Elasticsearch index '{IndexName}'.", IndexName);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed ensuring Elasticsearch index '{IndexName}'. Continuing.", IndexName);
        }
    }

    private static bool TryGetContactPayload(OutboxMessage envelope, out ContactEventPayload? contactPayload)
    {
        try
        {
            contactPayload = JsonSerializer.Deserialize<ContactEventPayload>(envelope.Payload!, JsonOptions);
            if (contactPayload?.Contact is null)
            {
                return false;
            }
        }
        catch
        {
            contactPayload = null;
            return false;
        }

        return true;
    }
}
