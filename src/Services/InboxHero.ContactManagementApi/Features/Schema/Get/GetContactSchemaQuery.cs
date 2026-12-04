namespace InboxHero.ContactManagementApi.Features.Schema.Get;

public sealed record GetContactSchemaQuery(Guid TenantId) : IRequest<ContactSchema>;

public sealed class GetContactSchemaQueryHandler(ContactManagementDbContext dbContext)
    : IRequestHandler<GetContactSchemaQuery, ContactSchema>
{
    public async Task<ContactSchema> Handle(GetContactSchemaQuery request, CancellationToken cancellationToken)
    {
        var query = dbContext.ContactSchemas.AsNoTracking();
        if (dbContext.Database.IsCosmos())
        {
            query = query.WithPartitionKey(request.TenantId);
        }

        var schema = await query.FirstOrDefaultAsync(s => s.TenantId == request.TenantId, cancellationToken);

        return schema ?? new ContactSchema(request.TenantId);
    }
}
