namespace InboxHero.ContactManagement.Features.Contacts.Get;

public sealed record GetContactQuery(Guid TenantId, Guid Id) : IRequest<Contact?>;

public sealed class GetContactQueryHandler(ContactManagementDbContext dbContext) : IRequestHandler<GetContactQuery, Contact?>
{
    public async Task<Contact?> Handle(GetContactQuery request, CancellationToken cancellationToken)
    {
        var contact = await dbContext.Contacts
            .AsNoTracking()
            .WithTenantPartitionKey(dbContext, request.TenantId)
            .FirstOrDefaultAsync(c => c.Id == request.Id && c.TenantId == request.TenantId, cancellationToken)
            ?? throw new NotFoundException($"Contact with ID {request.Id} not found.");
        return contact;
    }
}
