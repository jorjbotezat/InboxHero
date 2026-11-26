using System.Diagnostics;
using System.Text.Json;

using Confluent.Kafka;

using Grpc.Core;

using InboxHero.CampaignService.AzureFunctions.Grpc.Protos.Campaign;
using InboxHero.Shared.Contracts.Messaging;

using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace InboxHero.CampaignService.AzureFunctions;

public sealed class TriggerScheduledCampaigns(
    IProducer<string, string> producer,
    ILoggerFactory loggerFactory,
    ListCampaignsService.ListCampaignsServiceClient client)
{
    private readonly ILogger _logger = loggerFactory.CreateLogger<TriggerScheduledCampaigns>();
    private readonly ListCampaignsService.ListCampaignsServiceClient _client = client;
    private const string TopicName = InboxHero.Shared.Aspire.TopicNames.CampaignEvents;
    private readonly IProducer<string, string> _producer = producer;

    [Function("TriggerScheduledCampaigns")]
    public async Task Run([TimerTrigger("0 */1 * * * *")] TimerInfo myTimer)
    {
        var request = new ListCampaignsRequest
        {
            ScheduledBefore = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTime(DateTime.UtcNow)
        };

        var failed = new HashSet<string>();
        var publishedCount = 0;

        using var call = _client.ListCampaigns(request);

        await foreach (var batch in call.ResponseStream.ReadAllAsync())
        {
            foreach (var campaign in batch.Campaigns)
            {
                ProduceCampaignEvent(campaign, failed);
                publishedCount++;
            }
        }

        _producer.Flush(TimeSpan.FromSeconds(10));
        LogPublishSummary(publishedCount, failed.Count);
    }

    private void ProduceCampaignEvent(Campaign campaign, HashSet<string> failed)
    {
        var message = BuildCampaignStartingMessage(campaign);

        try
        {
            _producer.Produce(TopicName, message, report =>
            {
                if (report.Error.IsError)
                {
                    _logger.LogError(
                        "Kafka delivery failed for campaign (id={CampaignId}): {Reason}",
                        campaign.CampaignId, report.Error.Reason);
                    failed.Add(campaign.CampaignId);
                }
            });
        }
        catch (ProduceException<string, string> ex)
        {
            _logger.LogError(ex, "Failed enqueuing campaign event (id={CampaignId}).", campaign.CampaignId);
            failed.Add(campaign.CampaignId);
        }
    }

    private static Message<string, string> BuildCampaignStartingMessage(Campaign campaign)
    {
        var envelope = new OutboxEnvelope
        {
            Id = Guid.NewGuid().ToString(),
            Type = "CampaignStartingDomainEvent",
            Payload = JsonSerializer.Serialize(new
            {
                campaign.CampaignId,
                campaign.TenantId
            }),
            TenantId = Guid.Parse(campaign.TenantId),
            OccurredOn = DateTime.UtcNow,
            CorrelationId = Activity.Current?.Id
        };

        return new Message<string, string>
        {
            Key = $"{campaign.TenantId}:{campaign.CampaignId}",
            Value = JsonSerializer.Serialize(envelope)
        };
    }

    private void LogPublishSummary(int publishedCount, int failedCount)
    {
        if (failedCount > 0)
        {
            _logger.LogWarning("TriggerScheduledCampaigns: {FailedCount} campaign(s) failed Kafka delivery.", failedCount);
        }

        if (publishedCount > 0)
        {
            _logger.LogInformation("TriggerScheduledCampaigns: enqueued {Count} campaign event(s) to {Topic}.",
                publishedCount - failedCount, TopicName);
        }
    }
}
