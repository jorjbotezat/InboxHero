using InboxHero.ContactManagement.Domain.ContactSchemaAggregate;

namespace InboxHero.ContactManagement.Features.Contacts.Schema;

public sealed class UpdateContactSchemaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut(
                "/contacts/schema",
                async (UpdateContactSchemaRequest request, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(request, sender, tenantContext, cancellationToken)
            )
            .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
            .Produces<ContactSchema>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .WithTags("ContactSchema")
            .WithName(nameof(UpdateContactSchemaEndpoint))
            .WithSummary("Upsert contact schema")
            .WithDescription("Replaces all custom field definitions for the tenant's contacts. Creates the schema if it doesn't exist.");
    }

    private static async Task<Ok<ContactSchema>> HandleAsync(
        UpdateContactSchemaRequest request,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var command = new UpdateContactSchemaCommand(
            TenantId: tenantContext.TenantId,
            FieldDefinitions: request.FieldDefinitions
        );

        var result = await sender.Send(command, cancellationToken);

        return TypedResults.Ok(result);
    }
}

public sealed record UpdateContactSchemaRequest(
    [Required(ErrorMessage = "FieldDefinitions is required")]
    [MaxLength(100, ErrorMessage = "A schema cannot define more than 100 custom fields")]
    List<FieldDefinitionRequest> FieldDefinitions
);
