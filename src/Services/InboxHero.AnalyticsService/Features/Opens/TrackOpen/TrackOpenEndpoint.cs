using InboxHero.AnalyticsService.Infrastructure;
using InboxHero.Shared.Contracts.Analytics;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace InboxHero.AnalyticsService.Features.Opens.TrackOpen;

public sealed class TrackOpenEndpoint : IEndpoint
{
    // 1×1 transparent GIF — always returned regardless of validation outcome so email clients don't retry
    private static readonly byte[] TrackingPixel = Convert.FromBase64String(
        "R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7");

    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        // Public endpoint — called by email clients when loading the tracking pixel.
        // No authentication required. HMAC signature prevents forged tracking events.
        app.MapGet("/t/o/{campaignId:guid}/{contactId:guid}",
            async (
                Guid campaignId,
                Guid contactId,
                [FromQuery(Name = "sig")] string? sig,
                HttpContext httpContext,
                ITrackingMetadataCache trackingCache,
                ITrackingEventPublisher trackingPublisher,
                TrackingUrlSigner signer,
                ILogger<TrackOpenEndpoint> logger) =>
                await HandleAsync(campaignId, contactId, sig, httpContext, trackingCache, trackingPublisher, signer, logger))
            .AllowAnonymous()
            .Produces(StatusCodes.Status200OK)
            .WithTags("Tracking")
            .WithName(nameof(TrackOpenEndpoint))
            .WithSummary("Track email open")
            .WithDescription("Logs an email-open event via Kafka stream and returns a 1×1 transparent GIF without database overhead");
    }

    internal static async Task<FileContentHttpResult> HandleAsync(
        Guid campaignId,
        Guid contactId,
        string? sig,
        HttpContext httpContext,
        ITrackingMetadataCache trackingCache,
        ITrackingEventPublisher trackingPublisher,
        TrackingUrlSigner signer,
        ILogger<TrackOpenEndpoint> logger)
    {
        // Always return the pixel — email clients must not retry on errors.
        // Absent signature: silently skip recording (no event, no error to email client).
        if (string.IsNullOrEmpty(sig))
        {
            return TypedResults.File(TrackingPixel, "image/gif");
        }

        // If signer is configured verify the signature; reject on mismatch.
        if (signer.IsConfigured && !signer.VerifyOpenSignature(campaignId, contactId, sig))
        {
            logger.LogWarning(
                "Invalid tracking signature for open event. CampaignId={CampaignId} ContactId={ContactId}",
                campaignId, contactId);
            return TypedResults.File(TrackingPixel, "image/gif");
        }

        var ct = httpContext.RequestAborted;
        var tenantId = await trackingCache.GetCampaignTenantIdAsync(campaignId, ct);

        if (tenantId == Guid.Empty)
        {
            logger.LogWarning(
                "Campaign snapshot not found for open event — skipping event publish. CampaignId={CampaignId}",
                campaignId);
            return TypedResults.File(TrackingPixel, "image/gif");
        }

        var eventPayload = new AnalyticsEventIngested(
            Id: $"{campaignId}-{contactId}-EmailOpened-{Guid.CreateVersion7():N}",
            EventType: AnalyticsEventType.EmailOpened,
            CampaignId: campaignId,
            ContactId: contactId,
            TenantId: tenantId,
            Timestamp: DateTimeOffset.UtcNow,
            LinkId: null,
            Url: null,
            UserAgent: httpContext.Request.Headers.UserAgent.ToString(),
            IpHash: IpHashHelper.Compute(httpContext.Connection.RemoteIpAddress?.ToString(), signer.IpHashKey));

        await trackingPublisher.EnqueueEventAsync(eventPayload, ct);

        return TypedResults.File(TrackingPixel, "image/gif");
    }
}
