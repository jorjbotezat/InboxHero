using InboxHero.Shared.Auth;

namespace InboxHero.SegmentationService.Features.Segments.ListContacts;

public class ListContactEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app
            .MapGet("/segments/{segmentId:guid}/contacts",
                async (Guid segmentId, [AsParameters] PaginationRequest pagination, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(segmentId, pagination, sender, tenantContext, cancellationToken))
            .Produces<PaginatedResult<ContactSearchDocument>>(StatusCodes.Status200OK)
            .WithTags(nameof(Segment))
            .WithName(nameof(ListContactEndpoint))
            .WithSummary("List contacts from segment (paginated)")
            .WithDescription("Retrieve paginated contacts from a specific segment")
            .RequireAuthorization(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner);
    }

    private async Task<Ok<PaginatedResult<ContactSearchDocument>>> HandleAsync(Guid segmentId, PaginationRequest pagination, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken)
    {
        var listSegmentQuery = new ListContactsQuery(
            TenantId: tenantContext.TenantId,
            SegmentId: segmentId,
            Page: pagination.Page,
            PageSize: pagination.PageSize);

        var contacts = await sender.Send(listSegmentQuery, cancellationToken);
        return TypedResults.Ok(contacts);
    }
}
