namespace InboxHero.ContactManagementApi.EventHandlers;

public sealed class ContactSchemaCreatedDomainEventHandler(
    ILogger<ContactSchemaCreatedDomainEventHandler> logger)
    : IRequestHandler<ContactSchemaCreatedDomainEvent>
{
    public Task Handle(ContactSchemaCreatedDomainEvent request, CancellationToken cancellationToken)
    {
        logger.LogInformation(
            "ContactSchema created. SchemaId={SchemaId} TenantId={TenantId} FieldCount={FieldCount}",
            request.Id,
            request.TenantId,
            request.FieldDefinitions.Count);

        return Task.CompletedTask;
    }
}
