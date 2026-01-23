namespace InboxHero.ContactManagementApi.Features.Contacts.Update;

public sealed record UpdateContactCommand(Guid TenantId, Guid Id, string? FirstName, string? LastName) : IRequest<Contact>;

public sealed class UpdateContactCommandHandler(ContactManagementDbContext dbContext) : IRequestHandler<UpdateContactCommand, Contact>
{
    public async Task<Contact> Handle(UpdateContactCommand request, CancellationToken cancellationToken)
    {
        var contact = await dbContext.Contacts.FindAsync([request.Id, request.TenantId], cancellationToken)
            ?? throw new NotFoundException($"Contact with ID {request.Id} not found.");

        contact.Update(request.FirstName, request.LastName);

        dbContext.Contacts.Update(contact);
        await dbContext.SaveChangesAsync(cancellationToken);

        return contact;
    }
}
