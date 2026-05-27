using InboxHero.ContactManagement.Domain.ContactSchemaAggregate;

namespace InboxHero.ContactManagement.Features.Contacts.Schema;

public sealed class GetContactSchemaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/contacts/schema",
                async (ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(sender, tenantContext, cancellationToken)
            )
            .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
            .Produces<ContactSchema>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .WithTags("ContactSchema")
            .WithName(nameof(GetContactSchemaEndpoint))
            .WithSummary("Get contact schema")
            .WithDescription("Retrieves the custom field schema for the tenant's contacts");
    }

    private static async Task<Results<Ok<ContactSchema>, NotFound>> HandleAsync(
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetContactSchemaQuery(tenantContext.TenantId), cancellationToken);

        return result is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(result);
    }
}
