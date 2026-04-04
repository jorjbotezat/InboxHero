using InboxHero.Shared.Auth;

namespace InboxHero.ContactManagementApi.Features.Contacts.Delete;

public sealed class DeleteContactEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapDelete(
                "/contacts/{id:guid}",
                async ([Description("The unique identifier of the contact to be deleted.")] Guid id, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(id, sender, tenantContext, cancellationToken)
            )
            .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags(nameof(Contact))
            .WithName(nameof(DeleteContactEndpoint))
            .WithSummary("Delete Contact")
            .WithDescription("Delete a contact by ID");
    }

    private async Task<NoContent> HandleAsync(Guid id, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken)
    {
        var query = new DeleteContactCommand(tenantContext.TenantId, id);
        await sender.Send(query, cancellationToken);
        return TypedResults.NoContent();
    }
}
