

using System.ComponentModel;

namespace InboxHero.ContactManagementApi.Features.Contacts.Delete;

public sealed class DeleteContactEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapDelete(
                "/contacts/{id:guid}",
                async ([Description("The unique identifier of the contact to be deleted.")] Guid id, ISender sender, CancellationToken cancellationToken) =>
                    await HandleAsync(id, sender, cancellationToken)
            )
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags(nameof(Contact))
            .WithName(nameof(DeleteContactEndpoint))
            .WithSummary("Delete Contact")
            .WithDescription("Delete a contact by ID");
    }

    private async Task<NoContent> HandleAsync(Guid id, ISender sender, CancellationToken cancellationToken)
    {
        var query = new DeleteContactCommand(Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af"), id);
        await sender.Send(query, cancellationToken);
        return TypedResults.NoContent();
    }
}
