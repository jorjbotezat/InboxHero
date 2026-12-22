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
                [FromQuery] CampaignKind? kind,
                ISender sender,
                ITenantContext tenantContext,
                CancellationToken cancellationToken) =>
                await HandleAsync(pagination, status, fromDate, toDate, kind, sender, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner)
            .Produces<PaginatedResult<CampaignResponse>>(StatusCodes.Status200OK)
            .WithTags("Campaigns")
            .WithName(nameof(ListCampaignsEndpoint))
            .WithSummary("List campaigns")
            .WithDescription("Retrieves a paginated list of campaigns with optional filters");
    }

    private static async Task<Ok<PaginatedResult<CampaignResponse>>> HandleAsync(
        PaginationRequest pagination,
        CampaignStatus? status,
        DateTime? fromDate,
        DateTime? toDate,
        CampaignKind? kind,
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
            ToDate: toDate,
            Kind: kind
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
