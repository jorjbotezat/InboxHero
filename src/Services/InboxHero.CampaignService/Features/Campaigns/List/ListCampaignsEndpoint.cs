namespace InboxHero.CampaignService.Features.Campaigns.List;

public sealed class ListCampaignsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/campaigns",
            async (
                [FromQuery] int page,
                [FromQuery] int pageSize,
                [FromQuery] CampaignStatus? status,
                [FromQuery] DateTime? fromDate,
                [FromQuery] DateTime? toDate,
                ISender sender,
                ITenantContext tenantContext,
                CancellationToken cancellationToken) =>
                await HandleAsync(page, pageSize, status, fromDate, toDate, sender, tenantContext, cancellationToken))
            .Produces<PaginatedResult<CampaignResponse>>(StatusCodes.Status200OK)
            .WithTags("Campaigns")
            .WithName(nameof(ListCampaignsEndpoint))
            .WithSummary("List campaigns")
            .WithDescription("Retrieves a paginated list of campaigns with optional filters");
    }

    private async Task<Ok<PaginatedResult<CampaignResponse>>> HandleAsync(
        int page,
        int pageSize,
        CampaignStatus? status,
        DateTime? fromDate,
        DateTime? toDate,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        // Default values
        if (page <= 0) page = 1;
        if (pageSize <= 0 || pageSize > 100) pageSize = 10;

        var query = new ListCampaignsQuery(
            TenantId: tenantContext.TenantId,
            Page: page,
            PageSize: pageSize,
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
