using InboxHero.ContactManagement.Domain.ContactSchemaAggregate;

namespace InboxHero.ContactManagementApi.Events;

public sealed record ContactSchemaCreatedDomainEvent(
    Guid TenantId,
    Guid Id,
    List<FieldDefinition> FieldDefinitions,
    DateTime CreatedAt,
    DateTime OccurredOnUtc
) : DomainEvent, IRequest
{
    public ContactSchemaCreatedDomainEvent(ContactSchema schema)
        : this(
            schema.TenantId,
            schema.Id,
            schema.FieldDefinitions.ToList(),
            schema.CreatedAt,
            DateTime.UtcNow)
    { }

    // For deserialization
    [JsonConstructor]
    public ContactSchemaCreatedDomainEvent() : this(default, default, [], default, default) { }
}
