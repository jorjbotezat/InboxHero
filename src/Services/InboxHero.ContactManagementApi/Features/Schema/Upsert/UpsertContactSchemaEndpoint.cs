namespace InboxHero.ContactManagementApi.Features.Schema.Upsert;

public sealed class UpsertContactSchemaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut(
                "/contacts/schema",
                async (UpsertContactSchemaRequest request, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(request, sender, tenantContext, cancellationToken)
            )
            .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
            .Produces<ContactSchema>(StatusCodes.Status200OK)
            .WithTags(nameof(ContactSchema))
            .WithName(nameof(UpsertContactSchemaEndpoint))
            .WithSummary("Upsert contact schema")
            .WithDescription("Create or update the custom fields schema for the current tenant");
    }

    private static async Task<Ok<ContactSchema>> HandleAsync(
        UpsertContactSchemaRequest request,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var command = new UpsertContactSchemaCommand(
            TenantId: tenantContext.TenantId,
            Fields: request.Fields ?? []
        );

        var result = await sender.Send(command, cancellationToken);
        return TypedResults.Ok(result);
    }
}

public sealed record UpsertContactSchemaRequest(
    IReadOnlyList<CustomFieldDefinitionDto>? Fields
);
