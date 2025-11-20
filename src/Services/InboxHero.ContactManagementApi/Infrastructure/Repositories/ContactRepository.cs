namespace InboxHero.ContactManagement.Infrastructure.Repositories;

using InboxHero.ContactManagementApi.Infrastructure.DbContexts;
using InboxHero.Shared.Kernel.Results;

using Microsoft.EntityFrameworkCore;

public class ContactRepository(ContactManagementDbContext dbContext) : IContactRepository
{
    private readonly ContactManagementDbContext _dbContext = dbContext;

    public async Task AddAsync(Contact contact, CancellationToken cancellationToken = default)
    {
        await _dbContext.Contacts.AddAsync(contact, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<Contact?> GetByIdAsync(Guid tenantId, Guid id, CancellationToken cancellationToken = default) =>
        await _dbContext.Contacts.FindAsync([id, tenantId], cancellationToken);

    public async Task DeleteAsync(Contact contact, CancellationToken cancellationToken = default)
    {
        _dbContext.Contacts.Remove(contact);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(Contact contact, CancellationToken cancellationToken = default)
    {
        _dbContext.Contacts.Update(contact);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<PaginatedResult<Contact>> GetPagedAsync(Guid tenantId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 50;
        if (pageSize > 500) pageSize = 500;

        var query = _dbContext.Contacts
            .AsNoTracking()
            .Where(c => c.TenantId == tenantId);

        // Get total count
        var total = await query.LongCountAsync(cancellationToken);

        if (total == 0)
        {
            return PaginatedResult<Contact>.Empty(page, pageSize);
        }

        // Cosmos DB limitation: Skip + OrderBy doesn't work with continuation tokens
        // Option 1: Remove OrderBy (fastest, but non-deterministic order)
        // Option 2: Use continuation tokens with proper pagination
        // For now, using Option 1 with Take only (no Skip for first page)
        
        var skip = (page - 1) * pageSize;
        
        if (skip >= total)
        {
            return PaginatedResult<Contact>.Empty(page, pageSize);
        }

        // Workaround: Remove OrderBy to avoid Cosmos DB limitation
        // Items will be returned in partition key order (TenantId)
        var items = await query
            .Skip(skip)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return PaginatedResult<Contact>.Create(items, page, pageSize, total);
    }
}
