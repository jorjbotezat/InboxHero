using InboxHero.Shared.Auth;

namespace InboxHero.CampaignService.Features.Campaigns.List;

public sealed class ListCampaignsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/campaigns",
            async (
                [AsParameters] PaginationRequest pagination,
                [FromQuery] CampaignStatus? status,
                [FromQuery] DateTime? fromDate,
                [FromQuery] DateTime? toDate,
                ISender sender,
                ITenantContext tenantContext,
                CancellationToken cancellationToken) =>
                await HandleAsync(pagination, status, fromDate, toDate, sender, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<PaginatedResult<CampaignResponse>>(StatusCodes.Status200OK)
            .WithTags("Campaigns")
            .WithName(nameof(ListCampaignsEndpoint))
            .WithSummary("List campaigns")
            .WithDescription("Retrieves a paginated list of campaigns with optional filters");
    }

    private async Task<Ok<PaginatedResult<CampaignResponse>>> HandleAsync(
        PaginationRequest pagination,
        CampaignStatus? status,
        DateTime? fromDate,
        DateTime? toDate,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var query = new ListCampaignsQuery(
            TenantId: tenantContext.TenantId,
            Page: pagination.Page,
            PageSize: pagination.PageSize,
            Status: status,
            FromDate: fromDate,
            ToDate: toDate
        );

        var result = await sender.Send(query, cancellationToken);

        var mappedItems = result.Items.Select(c => new CampaignResponse(c)).ToList();
        var response = new PaginatedResult<CampaignResponse>(
            mappedItems,
            result.Page,
            result.PageSize,
            result.TotalCount
        );

        return TypedResults.Ok(response);
    }
}
