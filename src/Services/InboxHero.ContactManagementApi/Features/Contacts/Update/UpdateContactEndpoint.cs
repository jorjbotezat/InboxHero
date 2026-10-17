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

    private static async Task<Ok<Contact>> HandleAsync(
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
            LastName: request.LastName,
            PhoneNumber: request.PhoneNumber,
            Company: request.Company,
            JobTitle: request.JobTitle,
            CustomFields: request.CustomFields
        );

        var result = await sender.Send(command, cancellationToken);
        return TypedResults.Ok(result);
    }
}

public sealed record UpdateContactRequest(
    [MaxLength(100, ErrorMessage = "First name cannot exceed 100 characters")]
    string? FirstName,
    [MaxLength(100, ErrorMessage = "Last name cannot exceed 100 characters")]
    string? LastName,
    [MaxLength(50, ErrorMessage = "Phone number cannot exceed 50 characters")]
    string? PhoneNumber = null,
    [MaxLength(150, ErrorMessage = "Company cannot exceed 150 characters")]
    string? Company = null,
    [MaxLength(150, ErrorMessage = "Job title cannot exceed 150 characters")]
    string? JobTitle = null,
    Dictionary<string, string?>? CustomFields = null
);
