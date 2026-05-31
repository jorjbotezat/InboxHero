namespace InboxHero.ContactManagementApi.EventHandlers;

public sealed class ContactSchemaUpdatedDomainEventHandler(
    ILogger<ContactSchemaUpdatedDomainEventHandler> logger)
    : IRequestHandler<ContactSchemaUpdatedDomainEvent>
{
    public Task Handle(ContactSchemaUpdatedDomainEvent request, CancellationToken cancellationToken)
    {
        logger.LogInformation(
            "ContactSchema updated. SchemaId={SchemaId} TenantId={TenantId} FieldCount={FieldCount}",
            request.Id,
            request.TenantId,
            request.FieldDefinitions.Count);

        return Task.CompletedTask;
    }
}
