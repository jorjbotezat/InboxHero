using InboxHero.Shared.Auth;

namespace InboxHero.ContactManagementApi.Features.Contacts.Update;

public class UpdateContactEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut(
                "/contacts/{id:guid}",
                async (Guid id, UpdateContactRequest request, ISender sender, ITenantContext tenantContext, CancellationToken cancellationToken) =>
                    await HandleAsync(id, request, sender, tenantContext, cancellationToken)
            )
            .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
            .Produces<Contact>(StatusCodes.Status200OK)
            .WithTags(nameof(Contact))
            .WithName(nameof(UpdateContactEndpoint))
            .WithSummary("Update contact")
            .WithDescription("Update an existing contact");
    }

    private async Task<Ok<Contact>> HandleAsync(
        Guid id,
        UpdateContactRequest request,
        ISender sender,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var command = new UpdateContactCommand(
            TenantId: tenantContext.TenantId,
            Id: id,
            FirstName: request.FirstName,
            LastName: request.LastName
        );

        var result = await sender.Send(command, cancellationToken);
        return TypedResults.Ok(result);
    }
}

public sealed record UpdateContactRequest(
    [MaxLength(100, ErrorMessage = "First name cannot exceed 100 characters")]
    string? FirstName,
    [MaxLength(100, ErrorMessage = "Last name cannot exceed 100 characters")]
    string? LastName
);
