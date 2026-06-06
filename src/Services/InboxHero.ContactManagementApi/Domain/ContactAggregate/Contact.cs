namespace InboxHero.ContactManagement.Domain.ContactAggregate;

public sealed class Contact : AuditableEntity, IAggregateRoot
{
    [DisallowNull] public EmailAddress Email { get; } = null!;

    public string? FirstName { get; private set; }

    public string? LastName { get; private set; }

    public string? PhoneNumber { get; private set; }

    public string? Company { get; private set; }

    public string? JobTitle { get; private set; }

    public Dictionary<string, string?> CustomFields { get; private set; } = new();

    public Contact(Guid tenantId, EmailAddress email, string? firstName, string? lastName,
        string? phoneNumber = null, string? company = null, string? jobTitle = null,
        Dictionary<string, string?>? customFields = null)
    {
        TenantId = tenantId != Guid.Empty ? tenantId : throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));
        Email = email ?? throw new ArgumentNullException(nameof(email));
        FirstName = firstName;
        LastName = lastName;
        PhoneNumber = phoneNumber;
        Company = company;
        JobTitle = jobTitle;
        CustomFields = customFields ?? new();
        AddDomainEvent(new ContactCreatedIntegrationEvent(
            TenantId,
            Id,
            Email.Value,
            FirstName,
            LastName,
            PhoneNumber,
            Company,
            JobTitle,
            new Dictionary<string, string?>(CustomFields),
            CreatedAt,
            LastModifiedAt,
            DateTime.UtcNow));
    }

    public void Update(string? firstName, string? lastName, string? phoneNumber, string? company,
        string? jobTitle, Dictionary<string, string?>? customFields)
    {
        FirstName = firstName;
        LastName = lastName;
        PhoneNumber = phoneNumber;
        Company = company;
        JobTitle = jobTitle;
        CustomFields = customFields ?? new();
        LastModifiedAt = DateTime.UtcNow;

        AddDomainEvent(new ContactUpdatedIntegrationEvent(
            TenantId,
            Id,
            Email.Value,
            FirstName,
            LastName,
            PhoneNumber,
            Company,
            JobTitle,
            new Dictionary<string, string?>(CustomFields),
            CreatedAt,
            LastModifiedAt,
            DateTime.UtcNow));
    }
}
