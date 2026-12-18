namespace InboxHero.ContactManagement.Features.Contacts.Create;

public sealed class CreateContactEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost(
                "/contacts",
                async (CreateContactRequest request, ISender sender, ITenantContext tenantContext, LinkGenerator linker, CancellationToken cancellationToken) =>
                    await HandleAsync(request, sender, tenantContext, linker, cancellationToken: cancellationToken)
            )
            .RequireAuthorization(InboxHeroPolicies.RequiresContactManager)
            .Produces<CreateContactResponse>(StatusCodes.Status201Created)
            .WithTags(nameof(Contact))
            .WithName(nameof(CreateContactEndpoint))
            .WithSummary("Create contact")
            .WithDescription("Create a new contact");
    }

    public async Task<Created<CreateContactResponse>> HandleAsync(
        CreateContactRequest request,
        ISender sender,
        ITenantContext tenantContext,
        LinkGenerator linker,
        CancellationToken cancellationToken)
    {
        var command = new CreateContactCommand(
            TenantId: tenantContext.TenantId,
            Email: request.Email,
            FirstName: request.FirstName,
            LastName: request.LastName,
            PhoneNumber: request.PhoneNumber,
            Company: request.Company,
            JobTitle: request.JobTitle,
            CustomFields: request.CustomFields
        );

        var result = await sender.Send(command, cancellationToken);

        var path = linker.GetPathByName(nameof(GetContactEndpoint), new { id = result.Id });

        return TypedResults.Created(path, result);
    }
}

public sealed record CreateContactRequest(
    [Required(ErrorMessage = "Email is required")]
    [EmailAddress(ErrorMessage = "Email must be a valid email address")]
    [MaxLength(255, ErrorMessage = "Email cannot exceed 255 characters")]
    string Email,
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

public sealed record CreateContactResponse(
    Guid Id,
    Guid TenantId,
    string Email,
    string? FirstName,
    string? LastName,
    string? PhoneNumber,
    string? Company,
    string? JobTitle,
    IReadOnlyDictionary<string, string> CustomFields,
    DateTime CreatedAt,
    DateTime? LastModifiedAt)
{
    public CreateContactResponse(Contact contact) : this(
        contact.Id,
        contact.TenantId,
        contact.Email.Value,
        contact.FirstName,
        contact.LastName,
        contact.PhoneNumber,
        contact.Company,
        contact.JobTitle,
        contact.CustomFields,
        contact.CreatedAt,
        contact.LastModifiedAt)
    { }
}
