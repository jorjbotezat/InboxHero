namespace InboxHero.ContactManagementApi.Features.Contacts.List;

public sealed record ListContactsQuery(Guid TenantId) : IRequest<IReadOnlyCollection<Contact>>;

public sealed class ListContactsQueryHandler(IContactRepository contactRepository) : IRequestHandler<ListContactsQuery, IReadOnlyCollection<Contact>>
{
    private readonly IContactRepository _contactRepository = contactRepository;
    public async Task<IReadOnlyCollection<Contact>> Handle(ListContactsQuery request, CancellationToken cancellationToken) =>
        await _contactRepository.GetAllAsync(request.TenantId);
}
