using InboxHero.Shared.Contracts.Contacts;

namespace InboxHero.SegmentationService.Features.Segments.ListContacts;

public class ListContactEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app
            .MapGet("/segments/{segmentId:guid}/contacts",
                async (Guid segmentId, int? page, int? pageSize, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(segmentId, page, pageSize, sender, cancellationToken))
            .Produces<PaginatedResult<ContactSearchDocument>>(StatusCodes.Status200OK)
            .WithTags(nameof(Segment))
            .WithName(nameof(ListContactEndpoint))
            .WithSummary("List contacts from segment (paginated)")
            .WithDescription("Retrieve paginated contacts from a specific segment");
    }

    private async Task<Ok<PaginatedResult<ContactSearchDocument>>> HandleAsync(Guid segmentId, int? page, int? pageSize, ISender sender, CancellationToken cancellationToken)
    {
        var p = (page is null or < 1) ? 1 : page.Value;
        var ps = (pageSize is null or < 1) ? 50 : Math.Min(pageSize.Value, 500);

        var listSegmentQuery = new ListContactsQuery(
            TenantId: Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af"),
            SegmentId: segmentId,
            Page: p,
            PageSize: ps);

        var contacts = await sender.Send(listSegmentQuery, cancellationToken);
        return TypedResults.Ok(contacts);
    }
}
