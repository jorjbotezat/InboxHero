using InboxHero.Shared.Auth;

namespace InboxHero.AnalyticsService.Features.Summaries.GetLinkSummaries;

public sealed class GetLinkSummariesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/analytics/campaigns/{campaignId:guid}/links",
            async (
                Guid campaignId,
                [AsParameters] PaginationRequest pagination,
                ISender sender,
                ITenantContext tenantContext,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
                await HandleAsync(campaignId, pagination, sender, tenantContext, httpContext, cancellationToken))
            .Produces<List<LinkSummaryDto>>(StatusCodes.Status200OK)
            .RequireAuthorization(InboxHeroPolicies.RequiresAnalystOrTenantOwner)
            .WithTags("Analytics")
            .WithName(nameof(GetLinkSummariesEndpoint))
            .WithSummary("Get campaign link click summaries")
            .WithDescription("Returns per-link click statistics for a campaign from precomputed materialized views. Use ?page=1&pageSize=10 for pagination.");
    }

    private static async Task<Ok<List<LinkSummaryDto>>> HandleAsync(
        Guid campaignId,
        PaginationRequest pagination,
        ISender sender,
        ITenantContext tenantContext,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var query = new GetLinkSummariesQuery(campaignId, tenantContext.TenantId, pagination.Page, pagination.PageSize);
        var result = await sender.Send(query, cancellationToken);

        httpContext.Response.Headers.CacheControl = "public, max-age=30";
        return TypedResults.Ok(result);
    }
}

public sealed record LinkSummaryDto(
    Guid CampaignId, Guid LinkId,
    string OriginalUrl,
    long TotalClicks, long UniqueClicks);

