namespace InboxHero.ContactManagement.Domain.ContactAggregate;
public interface IContactRepository
{
    Task AddAsync(Contact contact, CancellationToken cancellationToken = default);
    Task<Contact?> GetByIdAsync(Guid tenantId, Guid id, CancellationToken cancellationToken = default);
    Task<PaginatedResult<Contact>> GetPagedAsync(Guid tenantId, int page, int pageSize, CancellationToken cancellationToken = default);
    Task DeleteAsync(Contact contact, CancellationToken cancellationToken = default);
    Task UpdateAsync(Contact contact, CancellationToken cancellationToken = default);
}
