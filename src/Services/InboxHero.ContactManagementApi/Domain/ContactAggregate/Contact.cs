namespace InboxHero.ContactManagement.Domain.ContactAggregate;

public class Contact() : AuditableEntity, IAggregateRoot
{
    public Guid TenantId { get; }

    [DisallowNull]
    public EmailAddress Email { get; } = null!;

    public string? FirstName { get; private set; }

    public string? LastName { get; private set; }

    public override string Type => GetType().Name;

    public Contact(Guid tenantId, EmailAddress email, string? firstName, string? lastName) : this()
    {
        TenantId = tenantId != Guid.Empty ? tenantId : throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));
        Email = email ?? throw new ArgumentNullException(nameof(email));
        FirstName = firstName;
        LastName = lastName;
    }

    public void Update(string? firstName, string? lastName)
    {
        FirstName = firstName;
        LastName = lastName;
        LastModifiedAt = DateTime.UtcNow;
    }
}
