using System.Text.Json;

using Confluent.Kafka;

using InboxHero.CampaignService.AzureFunctions.Grpc.Protos.Campaign;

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
    private const string TopicName = "campaigns-events";
    private readonly IProducer<string, string> _producer = producer;

    [Function("TriggerScheduledCampaigns")]
    public async Task Run([TimerTrigger("0 */1 * * * *")] TimerInfo myTimer)
    {
        var request = new ListCampaignsRequest
        {
            ScheduledBefore = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTime(DateTime.UtcNow)
        };

        var response = _client.ListCampaigns(request);

        foreach (var campaign in response.Campaigns)
        {
            await _producer.ProduceAsync(TopicName, new Message<string, string>
            {
                Key = $"{campaign.TenantId}:{campaign.CampaignId}",
                Value = JsonSerializer.Serialize(new Envelope(
                    type: "CampaignStartingDomainEvent",
                    payload: JsonSerializer.Serialize(new
                    {
                        campaign.CampaignId,
                        campaign.TenantId
                    })))
            });
        }
    }

    private sealed record Envelope(string type, string payload);
}
