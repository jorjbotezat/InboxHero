namespace InboxHero.ContactManagement.Features.Contacts.Create;

public sealed record CreateContactCommand(Guid TenantId, string Email, string? FirstName, string? LastName) : IRequest<Contact>;

public sealed class CreateContactCommandHandler(ContactManagementDbContext dbContext) : IRequestHandler<CreateContactCommand, Contact>
{
    public async Task<Contact> Handle(CreateContactCommand request, CancellationToken cancellationToken)
    {
        var contact = new Contact
            (
                tenantId: request.TenantId,
                email: new(request.Email),
                firstName: request.FirstName,
                lastName: request.LastName
            );

        await dbContext.Contacts.AddAsync(contact, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        return contact;
    }
}
