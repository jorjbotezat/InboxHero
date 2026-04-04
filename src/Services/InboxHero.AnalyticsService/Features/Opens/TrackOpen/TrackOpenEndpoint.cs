using System.Text.Json;
using InboxHero.AnalyticsService.Infrastructure;
using InboxHero.Shared.Outbox;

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
                AnalyticsDbContext db,
                TrackingUrlSigner signer,
                ILogger<TrackOpenEndpoint> logger) =>
                await HandleAsync(campaignId, contactId, sig, httpContext, db, signer, logger))
            .AllowAnonymous()
            .Produces(StatusCodes.Status200OK)
            .WithTags("Tracking")
            .WithName(nameof(TrackOpenEndpoint))
            .WithSummary("Track email open")
            .WithDescription("Logs an email-open event via the outbox when the tracking pixel is loaded and returns a 1×1 transparent GIF");
    }

    private static async Task<FileContentHttpResult> HandleAsync(
        Guid campaignId,
        Guid contactId,
        string? sig,
        HttpContext httpContext,
        AnalyticsDbContext db,
        TrackingUrlSigner signer,
        ILogger<TrackOpenEndpoint> logger)
    {
        // Always return the pixel — email clients must not retry on errors.
        // Absent signature: silently skip recording (no event, no error to email client).
        if (string.IsNullOrEmpty(sig))
            return TypedResults.File(TrackingPixel, "image/gif");

        // If signer is configured verify the signature; reject on mismatch.
        if (signer.IsConfigured && !signer.VerifyOpenSignature(campaignId, contactId, sig))
        {
            logger.LogWarning(
                "Invalid tracking signature for open event. CampaignId={CampaignId} ContactId={ContactId}",
                campaignId, contactId);
            return TypedResults.File(TrackingPixel, "image/gif");
        }

        var tenantId = await db.CampaignSnapshots
            .Where(s => s.CampaignId == campaignId)
            .Select(s => s.TenantId)
            .FirstOrDefaultAsync();

        if (tenantId == Guid.Empty)
        {
            logger.LogWarning(
                "Campaign snapshot not found for open event — skipping outbox write. CampaignId={CampaignId}",
                campaignId);
            return TypedResults.File(TrackingPixel, "image/gif");
        }

        var eventPayload = new AnalyticsEventIngested(
            Id: $"{campaignId}-{contactId}-EmailOpened-{DateTimeOffset.UtcNow.Ticks}",
            EventType: AnalyticsEventType.EmailOpened,
            CampaignId: campaignId,
            ContactId: contactId,
            TenantId: tenantId,
            Timestamp: DateTimeOffset.UtcNow,
            LinkId: null,
            Url: null,
            UserAgent: httpContext.Request.Headers.UserAgent.ToString(),
            IpHash: IpHashHelper.Compute(httpContext.Connection.RemoteIpAddress?.ToString(), signer.IpHashKey));

        db.OutboxMessages.Add(new OutboxMessage
        {
            Id = eventPayload.Id,
            Type = nameof(AnalyticsEventIngested),
            Payload = JsonSerializer.Serialize(eventPayload),
            TenantId = tenantId,
            OccurredOn = DateTime.UtcNow
        });

        await db.SaveChangesAsync();

        return TypedResults.File(TrackingPixel, "image/gif");
    }
}

