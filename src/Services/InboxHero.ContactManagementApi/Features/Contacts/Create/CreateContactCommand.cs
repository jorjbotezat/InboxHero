namespace InboxHero.ContactManagement.Features.Contacts.Create;

public sealed record CreateContactCommand(
    Guid TenantId,
    string Email,
    string? FirstName,
    string? LastName,
    string? PhoneNumber = null,
    string? Company = null,
    string? JobTitle = null,
    IReadOnlyDictionary<string, string?>? CustomFields = null
) : IRequest<CreateContactResponse>;

public sealed class CreateContactCommandHandler(ContactManagementDbContext dbContext) : IRequestHandler<CreateContactCommand, CreateContactResponse>
{
    public async Task<CreateContactResponse> Handle(CreateContactCommand request, CancellationToken cancellationToken)
    {
        var schema = await dbContext.ContactSchemasForTenant(request.TenantId)
            .AsNoTracking()
            .FirstOrDefaultAsync(cancellationToken);

        var contact = new Contact(
            tenantId: request.TenantId,
            email: new(request.Email),
            firstName: request.FirstName,
            lastName: request.LastName,
            phoneNumber: request.PhoneNumber,
            company: request.Company,
            jobTitle: request.JobTitle,
            customFields: request.CustomFields,
            schema: schema
        );

        await dbContext.Contacts.AddAsync(contact, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        return new CreateContactResponse(contact);
    }
}
