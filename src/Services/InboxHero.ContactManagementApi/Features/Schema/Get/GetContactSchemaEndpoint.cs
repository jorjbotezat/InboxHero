namespace InboxHero.ContactManagementApi.Features.Schema.Get;

public sealed class GetContactSchemaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/contacts/schema",
                async (ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(sender, tenantContext, cancellationToken)
            )
            .RequireAuthorization(InboxHeroPolicies.RequiresContactSchemaReader)
            .Produces<ContactSchema>(StatusCodes.Status200OK)
            .WithTags(nameof(ContactSchema))
            .WithName(nameof(GetContactSchemaEndpoint))
            .WithSummary("Get contact schema")
            .WithDescription("Get the custom fields schema for the current tenant");
    }

    private static async Task<Ok<ContactSchema>> HandleAsync(
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetContactSchemaQuery(tenantContext.TenantId), cancellationToken);
        return TypedResults.Ok(result);
    }
}
