using InboxHero.ContactManagement.Domain.ContactAggregate;
using MediatR;

namespace InboxHero.ContactManagement.Features.Contacts.Get
{
    public sealed record GetContactQuery( Guid TenantId, Guid Id) : IRequest<Contact?>;

    public sealed class GetContactQueryHandler(IContactRepository contactRepository) : IRequestHandler<GetContactQuery, Contact?>
    {
        private readonly IContactRepository _contactRepository = contactRepository;

        public async Task<Contact?> Handle(GetContactQuery request, CancellationToken cancellationToken)
        {
            return await _contactRepository.GetByIdAsync(request.TenantId, request.Id);
        }
    }
}
