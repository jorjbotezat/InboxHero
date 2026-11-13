using Grpc.Core;
using InboxHero.AnalyticsService.Infrastructure;
using InboxHero.Shared.Contracts.Analytics;

namespace InboxHero.AnalyticsService.Grpc.Services;

public sealed class TrackingSimulationGrpcService(
    ITrackingMetadataCache trackingCache,
    ITrackingEventPublisher trackingPublisher,
    TrackingUrlSigner signer,
    ILogger<TrackingSimulationGrpcService> logger) : TrackingSimulation.TrackingSimulationBase
{
    public override async Task<TrackResponse> TrackOpen(TrackOpenRequest request, ServerCallContext context)
    {
        if (!Guid.TryParse(request.CampaignId, out var campaignId) ||
            !Guid.TryParse(request.ContactId, out var contactId))
        {
            return new TrackResponse { Success = false, Message = "Invalid campaign or contact GUID" };
        }

        if (string.IsNullOrEmpty(request.Signature))
        {
            return new TrackResponse { Success = false, Message = "Missing signature" };
        }

        if (signer.IsConfigured && !signer.VerifyOpenSignature(campaignId, contactId, request.Signature))
        {
            logger.LogWarning("Simulation open: Invalid signature for CampaignId={CampaignId} ContactId={ContactId}",
                campaignId, contactId);
            return new TrackResponse { Success = false, Message = "Invalid signature" };
        }

        var tenantId = await trackingCache.GetCampaignTenantIdAsync(campaignId, context.CancellationToken);
        if (tenantId == Guid.Empty)
        {
            logger.LogWarning("Simulation open: Campaign not found for CampaignId={CampaignId}", campaignId);
            return new TrackResponse { Success = false, Message = "Campaign not found" };
        }

        var timestamp = request.Timestamp is not null
            ? request.Timestamp.ToDateTimeOffset()
            : DateTimeOffset.UtcNow;

        var eventPayload = new AnalyticsEventIngested(
            Id: $"{campaignId}-{contactId}-EmailOpened-sim-{Guid.CreateVersion7():N}",
            EventType: AnalyticsEventType.EmailOpened,
            CampaignId: campaignId,
            ContactId: contactId,
            TenantId: tenantId,
            Timestamp: timestamp,
            LinkId: null,
            Url: null,
            UserAgent: !string.IsNullOrEmpty(request.UserAgent) ? request.UserAgent : "Simulated/InboxHeroLoadTest",
            IpHash: null);

        await trackingPublisher.EnqueueEventAsync(eventPayload, context.CancellationToken);

        return new TrackResponse { Success = true, Message = "Open event tracked" };
    }

    public override async Task<TrackResponse> TrackClick(TrackClickRequest request, ServerCallContext context)
    {
        if (!Guid.TryParse(request.CampaignId, out var campaignId) ||
            !Guid.TryParse(request.ContactId, out var contactId) ||
            !Guid.TryParse(request.LinkId, out var linkId))
        {
            return new TrackResponse { Success = false, Message = "Invalid GUID" };
        }

        if (string.IsNullOrEmpty(request.Signature))
        {
            return new TrackResponse { Success = false, Message = "Missing signature" };
        }

        if (signer.IsConfigured && !signer.VerifyClickSignature(linkId, campaignId, contactId, request.Signature))
        {
            logger.LogWarning("Simulation click: Invalid signature for LinkId={LinkId} CampaignId={CampaignId}",
                linkId, campaignId);
            return new TrackResponse { Success = false, Message = "Invalid signature" };
        }

        var link = await trackingCache.GetLinkInfoAsync(linkId, context.CancellationToken);
        if (link is null || link.CampaignId != campaignId)
        {
            logger.LogWarning("Simulation click: Link not found or campaign mismatch for LinkId={LinkId}", linkId);
            return new TrackResponse { Success = false, Message = "Link not found or campaign mismatch" };
        }

        var timestamp = request.Timestamp is not null
            ? request.Timestamp.ToDateTimeOffset()
            : DateTimeOffset.UtcNow;

        var eventPayload = new AnalyticsEventIngested(
            Id: $"{campaignId}-{contactId}-LinkClicked-sim-{linkId}-{Guid.CreateVersion7():N}",
            EventType: AnalyticsEventType.LinkClicked,
            CampaignId: campaignId,
            ContactId: contactId,
            TenantId: link.TenantId,
            Timestamp: timestamp,
            LinkId: linkId,
            Url: link.OriginalUrl,
            UserAgent: !string.IsNullOrEmpty(request.UserAgent) ? request.UserAgent : "Simulated/InboxHeroLoadTest",
            IpHash: null);

        await trackingPublisher.EnqueueEventAsync(eventPayload, context.CancellationToken);

        return new TrackResponse { Success = true, Message = "Click event tracked" };
    }
}
