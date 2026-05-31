using InboxHero.ContactManagement.Domain.ContactSchemaAggregate;

namespace InboxHero.ContactManagementApi.EventHandlers;

public sealed class TenantCreatedEventHandler(
    ContactManagementDbContext dbContext,
    ILogger<TenantCreatedEventHandler> logger)
    : IRequestHandler<TenantCreatedEvent>
{
    public async Task Handle(TenantCreatedEvent request, CancellationToken cancellationToken)
    {
        var schema = new ContactSchema(request.TenantId, []);
        dbContext.ContactSchemas.Add(schema);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Created empty ContactSchema for new tenant. TenantId={TenantId} TenantName={TenantName}",
            request.TenantId,
            request.Name);
    }
}
