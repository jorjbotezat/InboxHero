namespace InboxHero.AnalyticsService.Features.Snapshots.GetCampaignSnapshot;

public sealed class GetCampaignSnapshotEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/analytics/campaigns/{campaignId:guid}/snapshot",
            async (
                Guid campaignId,
                ISender sender,
                ITenantContext tenantContext,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
                await HandleAsync(campaignId, sender, tenantContext, httpContext, cancellationToken))
            .Produces<CampaignSnapshotResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(InboxHeroPolicies.RequiresAnalystOrTenantOwner)
            .WithTags("Analytics")
            .WithName(nameof(GetCampaignSnapshotEndpoint))
            .WithSummary("Get campaign snapshot details")
            .WithDescription("Returns the captured campaign snapshot including the segment name, template ID, and rendered HTML template.");
    }

    private static async Task<Results<Ok<CampaignSnapshotResponse>, NotFound>> HandleAsync(
        Guid campaignId,
        ISender sender,
        ITenantContext tenantContext,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var query = new GetCampaignSnapshotQuery(campaignId, tenantContext.TenantId);
        var result = await sender.Send(query, cancellationToken);

        if (result is null)
        {
            return TypedResults.NotFound();
        }

        httpContext.Response.Headers.CacheControl = "public, max-age=30";
        return TypedResults.Ok(result);
    }
}

public sealed record CampaignSnapshotResponse(
    Guid CampaignId,
    Guid TenantId,
    string CampaignName,
    string FromName,
    string FromEmail,
    string Subject,
    Guid SegmentId,
    string SegmentName,
    Guid TemplateId,
    string HtmlTemplate,
    int RecipientCount,
    DateTimeOffset CreatedAt);
