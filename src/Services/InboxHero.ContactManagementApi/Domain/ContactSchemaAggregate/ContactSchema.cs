namespace InboxHero.ContactManagement.Domain.ContactSchemaAggregate;

public sealed class ContactSchema : AuditableEntity, IAggregateRoot
{
    private readonly List<FieldDefinition> _fieldDefinitions = [];

    public IReadOnlyCollection<FieldDefinition> FieldDefinitions => _fieldDefinitions.AsReadOnly();

    public ContactSchema(Guid tenantId, IEnumerable<FieldDefinition> fieldDefinitions)
    {
        TenantId = tenantId != Guid.Empty ? tenantId : throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));
        _fieldDefinitions.AddRange(fieldDefinitions ?? throw new ArgumentNullException(nameof(fieldDefinitions)));

        var names = _fieldDefinitions.Select(f => f.Name).ToList();
        if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count)
        {
            throw new ArgumentException("Field definition names must be unique.", nameof(fieldDefinitions));
        }

        AddDomainEvent(new ContactSchemaCreatedDomainEvent(this));
    }

    // Parameterless constructor for EF Core
    private ContactSchema() { }

    public void UpdateFieldDefinitions(IEnumerable<FieldDefinition> fieldDefinitions)
    {
        var newDefs = (fieldDefinitions ?? throw new ArgumentNullException(nameof(fieldDefinitions))).ToList();

        var names = newDefs.Select(f => f.Name).ToList();
        if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count)
        {
            throw new ArgumentException("Field definition names must be unique.", nameof(fieldDefinitions));
        }

        _fieldDefinitions.Clear();
        _fieldDefinitions.AddRange(newDefs);
        LastModifiedAt = DateTime.UtcNow;

        AddDomainEvent(new ContactSchemaUpdatedDomainEvent(this));
    }
}
