namespace InboxHero.AnalyticsService.Features.Summaries.GetCampaignSummary;

public sealed class GetCampaignSummaryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/analytics/campaigns/{campaignId:guid}",
            async (Guid campaignId, ISender sender, ITenantContext tenantContext, HttpContext httpContext, CancellationToken cancellationToken) =>
                await HandleAsync(campaignId, sender, tenantContext, httpContext, cancellationToken))
            .Produces<CampaignSummaryResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .RequireAuthorization(InboxHeroPolicies.RequiresAnalystOrTenantOwner)
            .WithTags("Analytics")
            .WithName(nameof(GetCampaignSummaryEndpoint))
            .WithSummary("Get campaign analytics summary")
            .WithDescription("Returns aggregated send/open/click statistics for a campaign from precomputed materialized views");
    }

    private static async Task<Results<Ok<CampaignSummaryResponse>, NotFound>> HandleAsync(
        Guid campaignId,
        ISender sender,
        ITenantContext tenantContext,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var query = new GetCampaignSummaryQuery(campaignId, tenantContext.TenantId);
        var result = await sender.Send(query, cancellationToken);

        if (result is null)
        {
            return TypedResults.NotFound();
        }

        httpContext.Response.Headers.CacheControl = "public, max-age=30";
        return TypedResults.Ok(result);
    }
}

public sealed record CampaignSummaryResponse(
    Guid CampaignId, Guid TenantId,
    long EmailsSent, long EmailsOpened, long UniqueOpens,
    long TotalClicks, long UniqueClicks);

