namespace InboxHero.AnalyticsService.Features.Summaries.GetLinkSummaries;

public sealed class GetLinkSummariesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/analytics/campaigns/{campaignId:guid}/links",
            async (
                Guid campaignId,
                [FromQuery] int page,
                [FromQuery] int pageSize,
                ISender sender,
                ITenantContext tenantContext,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
                await HandleAsync(campaignId, page, pageSize, sender, tenantContext, httpContext, cancellationToken))
            .Produces<List<LinkSummaryDto>>(StatusCodes.Status200OK)
            .WithTags("Analytics")
            .WithName(nameof(GetLinkSummariesEndpoint))
            .WithSummary("Get campaign link click summaries")
            .WithDescription("Returns per-link click statistics for a campaign from precomputed materialized views. Use ?page=1&pageSize=50 for pagination.");
    }

    private static async Task<Ok<List<LinkSummaryDto>>> HandleAsync(
        Guid campaignId,
        int page,
        int pageSize,
        ISender sender,
        ITenantContext tenantContext,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var normalizedPage = page < 1 ? 1 : page;
        var normalizedPageSize = pageSize is < 1 or > 100 ? 50 : pageSize;

        var query = new GetLinkSummariesQuery(campaignId, tenantContext.TenantId, normalizedPage, normalizedPageSize);
        var result = await sender.Send(query, cancellationToken);

        httpContext.Response.Headers.CacheControl = "private, max-age=30";
        return TypedResults.Ok(result);
    }
}

public sealed record LinkSummaryDto(
    Guid CampaignId, Guid LinkId,
    long TotalClicks, long UniqueClicks);

