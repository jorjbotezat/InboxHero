using System.ComponentModel;

namespace InboxHero.ContactManagement.Features.Contacts.Get;

public sealed class GetContactEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/contacts/{id:guid}",
                async ([Description("The unique identifier of the contact to be retrieved.")] Guid id, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(id, sender, cancellationToken)
            )
            .Produces<Contact>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags(nameof(Contact))
            .WithName(nameof(GetContactEndpoint))
            .WithSummary("Get Contact")
            .WithDescription("Get a contact");
    }

    private async Task<Ok<Contact>> HandleAsync(
        Guid id, ISender sender, CancellationToken cancellationToken = default)
    {
        var tenantId = Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af");
        var result = await sender.Send(new GetContactQuery(tenantId, id), cancellationToken);
        return TypedResults.Ok(result);
    }
}
