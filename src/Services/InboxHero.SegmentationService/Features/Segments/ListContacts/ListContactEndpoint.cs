namespace InboxHero.SegmentationService.Features.Segments.ListContacts;

public class ListContactEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app
            .MapGet("/segments/{segmentId:guid}/contacts",
                async (Guid segmentId, ISender sender) =>
                await HandleAsync(segmentId, sender))
            .Produces<List<Contact>>(StatusCodes.Status200OK)
            .WithTags(nameof(Segment))
            .WithName(nameof(ListContactEndpoint))
            .WithSummary("List contacts from segments")
            .WithDescription("Retrieve a list of all contacts from a specific sengment");
    }

    private async Task<Ok<IReadOnlyCollection<Contact>>> HandleAsync(Guid segmentId, ISender sender)
    {
        var listSegmentQuery = new ListContactsQuery(Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af"), segmentId);

        var contacts = await sender.Send(listSegmentQuery);

        return TypedResults.Ok(contacts);
    }
}
