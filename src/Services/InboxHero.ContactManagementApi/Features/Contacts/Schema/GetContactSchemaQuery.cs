using InboxHero.ContactManagement.Domain.ContactSchemaAggregate;

namespace InboxHero.ContactManagement.Features.Contacts.Schema;

public sealed record GetContactSchemaQuery(Guid TenantId) : IRequest<ContactSchema?>;

public sealed class GetContactSchemaQueryHandler(ContactManagementDbContext dbContext)
    : IRequestHandler<GetContactSchemaQuery, ContactSchema?>
{
    public async Task<ContactSchema?> Handle(GetContactSchemaQuery request, CancellationToken cancellationToken)
    {
        return await dbContext.ContactSchemas
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == request.TenantId, cancellationToken);
    }
}
