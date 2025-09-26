using Microsoft.AspNetCore.Mvc;

namespace InboxHero.ContactManagementApi.Features.Contacts.Update;

public sealed record UpdateContactCommand(Guid TenantId, [FromRoute] Guid Id, string? FirstName, string? LastName) : IRequest<Contact>;

public sealed class UpdateContactCommandHandler(IContactRepository contactRepository) : IRequestHandler<UpdateContactCommand, Contact>
{
    private readonly IContactRepository _contactRepository = contactRepository;
    public async Task<Contact> Handle(UpdateContactCommand request, CancellationToken cancellationToken)
    {
        var contact = await _contactRepository.GetByIdAsync(request.TenantId, request.Id) ??
            throw new NotFoundException($"Contact with ID {request.Id} not found.");

        contact.Update(request.FirstName, request.LastName);

        await _contactRepository.UpdateAsync(contact, cancellationToken);
        return contact;
    }
}
