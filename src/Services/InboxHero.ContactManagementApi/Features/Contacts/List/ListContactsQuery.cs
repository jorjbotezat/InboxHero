namespace InboxHero.ContactManagementApi.Features.Contacts.List;

public sealed record ListContactsQuery(Guid TenantId, int Page, int PageSize)
    : IRequest<PaginatedResult<Contact>>;

public sealed class ListContactsQueryHandler(ContactManagementDbContext dbContext)
    : IRequestHandler<ListContactsQuery, PaginatedResult<Contact>>
{
    public async Task<PaginatedResult<Contact>> Handle(ListContactsQuery request, CancellationToken cancellationToken)
    {
        var page = request.Page < 1 ? 1 : request.Page;
        var pageSize = request.PageSize < 1 ? 50 : Math.Min(request.PageSize, 500);

        var query = dbContext.Contacts
            .AsNoTracking()
            .Where(c => c.TenantId == request.TenantId);

        var total = await query.LongCountAsync(cancellationToken);

        if (total == 0)
        {
            return PaginatedResult<Contact>.Empty(page, pageSize);
        }

        var skip = (page - 1) * pageSize;

        if (skip >= total)
        {
            return PaginatedResult<Contact>.Empty(page, pageSize);
        }

        // Cosmos DB: Items returned in partition key order (TenantId)
        var items = await query
            .Skip(skip)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return PaginatedResult<Contact>.Create(items, page, pageSize, total);
    }
}
