using InboxHero.ContactManagement.Domain.ContactSchemaAggregate;

namespace InboxHero.ContactManagementApi.Events;

public sealed record ContactSchemaUpdatedDomainEvent(
    Guid TenantId,
    Guid Id,
    List<FieldDefinition> FieldDefinitions,
    DateTime CreatedAt,
    DateTime? LastModifiedAt,
    DateTime OccurredOnUtc
) : DomainEvent, IRequest
{
    public ContactSchemaUpdatedDomainEvent(ContactSchema schema)
        : this(
            schema.TenantId,
            schema.Id,
            schema.FieldDefinitions.ToList(),
            schema.CreatedAt,
            schema.LastModifiedAt,
            DateTime.UtcNow)
    { }

    // For deserialization
    [JsonConstructor]
    public ContactSchemaUpdatedDomainEvent() : this(default, default, [], default, null, default) { }
}
