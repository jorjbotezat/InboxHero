namespace InboxHero.ContactManagement.Domain.ContactAggregate;

public interface IContactRepository
{
    Task AddAsync(Contact contact);
    Task<Contact?> GetByIdAsync(Guid tenantId, Guid id);
    Task<IReadOnlyCollection<Contact>> GetAllAsync(Guid tenantId);
    Task DeleteAsync(Contact contact);
    Task UpdateAsync(Contact contact);
}
