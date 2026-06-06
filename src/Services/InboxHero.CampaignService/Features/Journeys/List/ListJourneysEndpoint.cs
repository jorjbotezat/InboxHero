namespace InboxHero.CampaignService.Features.Journeys.List;

public sealed class ListJourneysEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/journeys",
            async (
                [AsParameters] PaginationRequest pagination,
                [FromQuery] JourneyStatus? status,
                ISender sender,
                ITenantContext tenantContext,
                CancellationToken cancellationToken) =>
                await HandleAsync(pagination, status, sender, tenantContext, cancellationToken))
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignView)
            .Produces<PaginatedResult<JourneyResponse>>(StatusCodes.Status200OK)
            .WithTags("Journeys")
            .WithName(nameof(ListJourneysEndpoint))
            .WithSummary("List journeys")
            .WithDescription("Retrieves a paginated list of automation journeys.");
    }

    private static async Task<Ok<PaginatedResult<JourneyResponse>>> HandleAsync(
        PaginationRequest pagination,
        JourneyStatus? status,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var query = new ListJourneysQuery(
            TenantId: tenantContext.TenantId,
            Page: pagination.Page,
            PageSize: pagination.PageSize,
            Status: status);

        var result = await sender.Send(query, cancellationToken);
        var mapped = result.Items.Select(JourneyResponse.FromEntity).ToList();
        return TypedResults.Ok(new PaginatedResult<JourneyResponse>(mapped, result.Page, result.PageSize, result.TotalCount));
    }
}
