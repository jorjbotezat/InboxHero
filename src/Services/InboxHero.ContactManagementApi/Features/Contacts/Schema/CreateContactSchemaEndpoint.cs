using InboxHero.ContactManagement.Domain.ContactSchemaAggregate;
using FieldType = InboxHero.ContactManagement.Domain.ContactSchemaAggregate.FieldType;

namespace InboxHero.ContactManagement.Features.Contacts.Schema;

public sealed class CreateContactSchemaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost(
                "/contacts/schema",
                async (CreateContactSchemaRequest request, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(request, sender, tenantContext, cancellationToken)
            )
            .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
            .Produces<ContactSchema>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .WithTags("ContactSchema")
            .WithName(nameof(CreateContactSchemaEndpoint))
            .WithSummary("Create contact schema")
            .WithDescription("Defines the custom field schema for the tenant's contacts");
    }

    private static async Task<Created<ContactSchema>> HandleAsync(
        CreateContactSchemaRequest request,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var command = new CreateContactSchemaCommand(
            TenantId: tenantContext.TenantId,
            FieldDefinitions: request.FieldDefinitions
        );

        var result = await sender.Send(command, cancellationToken);

        return TypedResults.Created($"/contacts/schema", result);
    }
}

public sealed record CreateContactSchemaRequest(
    [Required(ErrorMessage = "FieldDefinitions is required")]
    [MaxLength(100, ErrorMessage = "A schema cannot define more than 100 custom fields")]
    List<FieldDefinitionRequest> FieldDefinitions
);

public sealed record FieldDefinitionRequest(
    [Required(ErrorMessage = "Field name is required")]
    [MaxLength(50, ErrorMessage = "Field name cannot exceed 50 characters")]
    string Name,
    FieldType Type,
    bool IsRequired,
    [MaxLength(500, ErrorMessage = "ValidationRegex cannot exceed 500 characters")]
    string? ValidationRegex,
    [MaxLength(250, ErrorMessage = "ErrorMessage cannot exceed 250 characters")]
    string? ErrorMessage
);
