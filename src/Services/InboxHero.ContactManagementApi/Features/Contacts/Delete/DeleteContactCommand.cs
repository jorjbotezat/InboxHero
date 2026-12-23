namespace InboxHero.ContactManagementApi.Features.Contacts.Delete;

public sealed record DeleteContactCommand(Guid TenantId, Guid Id) : IRequest;

public sealed class DeleteContactCommandHandler(ContactManagementDbContext dbContext) : IRequestHandler<DeleteContactCommand>
{
    public async Task Handle(DeleteContactCommand request, CancellationToken cancellationToken)
    {
        var contact = await dbContext.Contacts.FindAsync([request.Id, request.TenantId], cancellationToken)
            ?? throw new NotFoundException($"Contact with ID {request.Id} not found.");

        contact.AddDomainEvent(contact.CreateDeletedEvent());

        dbContext.Contacts.Remove(contact);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
