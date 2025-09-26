namespace InboxHero.ContactManagementApi.Features.Contacts.Delete;

public sealed record DeleteContactCommand(Guid TenantId, Guid Id) : IRequest;

public sealed class DeleteContactCommandHandler(IContactRepository contactRepository) : IRequestHandler<DeleteContactCommand>
{
    private readonly IContactRepository _contactRepository = contactRepository;
    public async Task Handle(DeleteContactCommand request, CancellationToken cancellationToken)
    {
        var contact = await _contactRepository.GetByIdAsync(request.TenantId, request.Id, cancellationToken)
            ?? throw new NotFoundException($"Contact with ID {request.Id} not found.");

        contact.RemoveDomainEvent(new ContactDeletedDomainEvent(contact));

        await _contactRepository.DeleteAsync(contact, cancellationToken);
    }
}
