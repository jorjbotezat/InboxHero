namespace InboxHero.EmailSendingService.Infrastructure;

public sealed class GrpcJourneyStepCacheHydrator(
    JourneyCampaignsService.JourneyCampaignsServiceClient client) : IJourneyStepCacheHydrator
{
    public async Task EnsureHydratedAsync(Guid tenantId, Guid campaignId, CancellationToken ct = default) =>
        await client.EnsureJourneyStepCacheHydratedAsync(
            new JourneyStepCampaignActionRequest
            {
                TenantId = tenantId.ToString(),
                CampaignId = campaignId.ToString()
            },
            deadline: DateTime.UtcNow.AddMinutes(1),
            cancellationToken: ct);
}
