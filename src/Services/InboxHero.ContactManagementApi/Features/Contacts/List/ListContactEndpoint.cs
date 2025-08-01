

namespace InboxHero.ContactManagementApi.Features.Contacts.List;

public sealed class ListContactEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/contacts",
                async (ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(sender, cancellationToken)
            )
            .Produces<List<Contact>>(StatusCodes.Status200OK)
            .WithTags(nameof(Contact))
            .WithName(nameof(ListContactEndpoint))
            .WithSummary("List Contacts")
            .WithDescription("List all contacts for a tenant");
    }

    private async Task<Ok<IReadOnlyCollection<Contact>>> HandleAsync(ISender sender, CancellationToken cancellationToken)
    {
        var query = new ListContactsQuery(Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af"));

        var result = await sender.Send(query, cancellationToken);

        return TypedResults.Ok(result);
    }
}
