using InboxHero.Shared.Auth;

namespace InboxHero.ContactManagement.Features.Contacts.Get;

public sealed class GetContactEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/contacts/{id:guid}",
                async ([Description("The unique identifier of the contact to be retrieved.")] Guid id, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(id, sender, tenantContext, cancellationToken)
            )
            .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
            .Produces<Contact>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags(nameof(Contact))
            .WithName(nameof(GetContactEndpoint))
            .WithSummary("Get Contact")
            .WithDescription("Get a contact");
    }

    private async Task<Ok<Contact>> HandleAsync(
        Guid id, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken = default)
    {
        var result = await sender.Send(new GetContactQuery(tenantContext.TenantId, id), cancellationToken);
        return TypedResults.Ok(result);
    }
}
