namespace InboxHero.ContactManagementApi.Features.Contacts.Update;

public sealed record UpdateContactCommand(
    Guid TenantId,
    Guid Id,
    string? FirstName,
    string? LastName,
    string? PhoneNumber = null,
    string? Company = null,
    string? JobTitle = null,
    IReadOnlyDictionary<string, string?>? CustomFields = null
) : IRequest<Contact>;

public sealed class UpdateContactCommandHandler(ContactManagementDbContext dbContext) : IRequestHandler<UpdateContactCommand, Contact>
{
    public async Task<Contact> Handle(UpdateContactCommand request, CancellationToken cancellationToken)
    {
        var contact = await dbContext.Contacts.FindAsync([request.Id, request.TenantId], cancellationToken)
            ?? throw new NotFoundException($"Contact with ID {request.Id} not found.");

        var schema = await dbContext.ContactSchemas
            .AsNoTracking()
            .WithTenantPartitionKey(dbContext, request.TenantId)
            .FirstOrDefaultAsync(s => s.TenantId == request.TenantId, cancellationToken);

        contact.Update(
            firstName: request.FirstName,
            lastName: request.LastName,
            phoneNumber: request.PhoneNumber,
            company: request.Company,
            jobTitle: request.JobTitle,
            customFields: request.CustomFields,
            schema: schema);

        dbContext.Contacts.Update(contact);
        await dbContext.SaveChangesAsync(cancellationToken);

        return contact;
    }
}
