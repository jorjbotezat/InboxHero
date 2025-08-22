namespace InboxHero.ContactManagement.Infrastructure.Repositories;

public class ContactRepository(ContactManagementDbContext dbContext) : IContactRepository
{
    private readonly ContactManagementDbContext _dbContext = dbContext;

    public async Task AddAsync(Contact contact)
    {
        _dbContext.Contacts.Add(contact);
        await _dbContext.SaveChangesAsync();
    }

    public async Task<Contact?> GetByIdAsync(Guid tenantId, Guid id)
    {
        return await _dbContext.Contacts.FindAsync(id, tenantId);
    }

    public async Task<IReadOnlyCollection<Contact>> GetAllAsync(Guid tenantId)
    {
        return await _dbContext.Contacts
            .Where(c => c.TenantId == tenantId)
            .ToListAsync();
    }

    public async Task DeleteAsync(Contact contact)
    {
        _dbContext.Contacts.Remove(contact);
        await _dbContext.SaveChangesAsync();
    }

    public async Task UpdateAsync(Contact contact)
    {
        _dbContext.Contacts.Update(contact);
        await _dbContext.SaveChangesAsync();
    }
}
