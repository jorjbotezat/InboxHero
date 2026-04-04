using System.Text.Json;
using InboxHero.AnalyticsService.Infrastructure;
using InboxHero.Shared.Outbox;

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
                AnalyticsDbContext db,
                TrackingUrlSigner signer) =>
                await HandleAsync(linkId, campaignId, contactId, sig, httpContext, db, signer))
            .AllowAnonymous()
            .Produces(StatusCodes.Status302Found)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Tracking")
            .WithName(nameof(TrackClickEndpoint))
            .WithSummary("Track link click")
            .WithDescription("Logs a link-click event via the outbox and redirects the recipient to the original URL");
    }

    private static async Task<Results<RedirectHttpResult, NotFound, BadRequest>> HandleAsync(
        Guid linkId,
        Guid campaignId,
        Guid contactId,
        string? sig,
        HttpContext httpContext,
        AnalyticsDbContext db,
        TrackingUrlSigner signer)
    {
        // Always reject when signature is absent — no anonymous click tracking allowed.
        // When signer is configured, also verify the HMAC.
        if (string.IsNullOrEmpty(sig) || (signer.IsConfigured && !signer.VerifyClickSignature(linkId, campaignId, contactId, sig)))
            return TypedResults.BadRequest();

        var link = await db.CampaignLinks
            .Where(l => l.Id == linkId)
            .FirstOrDefaultAsync();

        if (link is null)
            return TypedResults.NotFound();

        var eventPayload = new AnalyticsEventIngested(
            Id: $"{campaignId}-{contactId}-LinkClicked-{linkId}-{DateTimeOffset.UtcNow.Ticks}",
            EventType: AnalyticsEventType.LinkClicked,
            CampaignId: campaignId,
            ContactId: contactId,
            TenantId: link.TenantId,
            Timestamp: DateTimeOffset.UtcNow,
            LinkId: linkId,
            Url: link.OriginalUrl,
            UserAgent: httpContext.Request.Headers.UserAgent.ToString(),
            IpHash: IpHashHelper.Compute(httpContext.Connection.RemoteIpAddress?.ToString(), signer.IpHashKey));

        db.OutboxMessages.Add(new OutboxMessage
        {
            Id = eventPayload.Id,
            Type = nameof(AnalyticsEventIngested),
            Payload = JsonSerializer.Serialize(eventPayload),
            TenantId = link.TenantId,
            OccurredOn = DateTime.UtcNow
        });

        await db.SaveChangesAsync();

        return TypedResults.Redirect(link.OriginalUrl, permanent: false);
    }
}

