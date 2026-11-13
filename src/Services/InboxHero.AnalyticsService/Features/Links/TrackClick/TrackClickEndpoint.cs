using InboxHero.AnalyticsService.Infrastructure;
using InboxHero.Shared.Contracts.Analytics;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace InboxHero.AnalyticsService.Features.Links.TrackClick;

public sealed class TrackClickEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        // Public endpoint — called by email recipients' browsers on link click.
        // No authentication required. HMAC signature prevents forged tracking events.
        app.MapGet("/t/c/{linkId:guid}",
            async (
                Guid linkId,
                [FromQuery(Name = "cid")] Guid campaignId,
                [FromQuery(Name = "ctid")] Guid contactId,
                [FromQuery(Name = "sig")] string? sig,
                HttpContext httpContext,
                ITrackingMetadataCache trackingCache,
                ITrackingEventPublisher trackingPublisher,
                TrackingUrlSigner signer) =>
                await HandleAsync(linkId, campaignId, contactId, sig, httpContext, trackingCache, trackingPublisher, signer))
            .AllowAnonymous()
            .Produces(StatusCodes.Status302Found)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Tracking")
            .WithName(nameof(TrackClickEndpoint))
            .WithSummary("Track link click")
            .WithDescription("Logs a link-click event via Kafka stream and redirects the recipient to the original URL without database overhead");
    }

    internal static async Task<Results<RedirectHttpResult, NotFound, BadRequest>> HandleAsync(
        Guid linkId,
        Guid campaignId,
        Guid contactId,
        string? sig,
        HttpContext httpContext,
        ITrackingMetadataCache trackingCache,
        ITrackingEventPublisher trackingPublisher,
        TrackingUrlSigner signer)
    {
        // Always reject when signature is absent — no anonymous click tracking allowed.
        // When signer is configured, also verify the HMAC.
        if (string.IsNullOrEmpty(sig) || (signer.IsConfigured && !signer.VerifyClickSignature(linkId, campaignId, contactId, sig)))
        {
            return TypedResults.BadRequest();
        }

        var ct = httpContext.RequestAborted;
        var link = await trackingCache.GetLinkInfoAsync(linkId, ct);

        // Link must exist and match the campaign specified in the query
        if (link is null || link.CampaignId != campaignId)
        {
            return TypedResults.NotFound();
        }

        var eventPayload = new AnalyticsEventIngested(
            Id: $"{campaignId}-{contactId}-LinkClicked-{linkId}-{Guid.CreateVersion7():N}",
            EventType: AnalyticsEventType.LinkClicked,
            CampaignId: campaignId,
            ContactId: contactId,
            TenantId: link.TenantId,
            Timestamp: DateTimeOffset.UtcNow,
            LinkId: linkId,
            Url: link.OriginalUrl,
            UserAgent: httpContext.Request.Headers.UserAgent.ToString(),
            IpHash: IpHashHelper.Compute(httpContext.Connection.RemoteIpAddress?.ToString(), signer.IpHashKey));

        await trackingPublisher.EnqueueEventAsync(eventPayload, ct);

        return TypedResults.Redirect(link.OriginalUrl, permanent: false);
    }
}
