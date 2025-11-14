namespace InboxHero.ContactManagementApi.Features.Contacts.List;

public sealed record ListContactsQuery(Guid TenantId, int Page, int PageSize)
    : IRequest<PaginatedResult<Contact>>;

public sealed class ListContactsQueryHandler(IContactRepository contactRepository)
    : IRequestHandler<ListContactsQuery, PaginatedResult<Contact>>
{
    private readonly IContactRepository _contactRepository = contactRepository;

    public async Task<PaginatedResult<Contact>> Handle(ListContactsQuery request, CancellationToken cancellationToken) =>
        await _contactRepository.GetPagedAsync(request.TenantId, request.Page, request.PageSize, cancellationToken);
}
