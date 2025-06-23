using System.Net.Mail;
using InboxHero.ContactManagement.Domain.ContactAggregate;
using MediatR;

namespace InboxHero.ContactManagement.Features.Contacts.Create
{
    public sealed record CreateContactCommand(string Email, string? FirstName, string? LastName) : IRequest<Contact>
    {
        public Guid TenantId { get; set; }
    }

    public sealed class CreateContactCommandHandler(IContactRepository contactRepository) : IRequestHandler<CreateContactCommand,Contact>
    {
        private readonly IContactRepository _contactRepository =  contactRepository;

        public async Task<Contact> Handle(CreateContactCommand request, CancellationToken cancellationToken)
        {
            var contact = new Contact
                (
                    id: Guid.NewGuid(),
                    tenantId: request.TenantId,
                    email: new(request.Email),
                    firstName: request.FirstName,
                    lastName: request.LastName
                );

            await _contactRepository.AddAsync(contact);

            return contact;
        }
    }

}
