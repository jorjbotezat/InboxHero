namespace InboxHero.ContactManagement.Domain.ContactAggregate;

public sealed class Contact : AuditableEntity, IAggregateRoot
{
    public const int MaxNameLength = 100;
    public const int MaxPhoneNumberLength = 50;
    public const int MaxCompanyLength = 150;
    public const int MaxJobTitleLength = 150;

    [DisallowNull] public EmailAddress Email { get; private set; } = null!;

    public string? FirstName { get; private set; }

    public string? LastName { get; private set; }

    public string? PhoneNumber { get; private set; }

    public string? Company { get; private set; }

    public string? JobTitle { get; private set; }

    public Dictionary<string, string> CustomFields { get; private set; } = [with(StringComparer.Ordinal)];

    public Contact(
        Guid tenantId,
        EmailAddress email,
        string? firstName,
        string? lastName,
        string? phoneNumber = null,
        string? company = null,
        string? jobTitle = null,
        IReadOnlyDictionary<string, string?>? customFields = null,
        ContactSchema? schema = null)
    {
        TenantId = tenantId != Guid.Empty ? tenantId : throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));
        Email = email ?? throw new ArgumentNullException(nameof(email));
        FirstName = NormalizeOptionalText(firstName, MaxNameLength, nameof(FirstName));
        LastName = NormalizeOptionalText(lastName, MaxNameLength, nameof(LastName));
        PhoneNumber = NormalizeOptionalText(phoneNumber, MaxPhoneNumberLength, nameof(PhoneNumber));
        Company = NormalizeOptionalText(company, MaxCompanyLength, nameof(Company));
        JobTitle = NormalizeOptionalText(jobTitle, MaxJobTitleLength, nameof(JobTitle));

        var (normalizedFields, searchCustomFields) = ResolveCustomFields(customFields, schema);
        CustomFields = normalizedFields;

        AddDomainEvent(CreateContactCreatedEvent(searchCustomFields));
    }

    private Contact()
    {
    }

    public void Update(
        string? firstName,
        string? lastName,
        string? phoneNumber = null,
        string? company = null,
        string? jobTitle = null,
        IReadOnlyDictionary<string, string?>? customFields = null,
        ContactSchema? schema = null)
    {
        FirstName = NormalizeOptionalText(firstName, MaxNameLength, nameof(FirstName));
        LastName = NormalizeOptionalText(lastName, MaxNameLength, nameof(LastName));
        PhoneNumber = NormalizeOptionalText(phoneNumber, MaxPhoneNumberLength, nameof(PhoneNumber));
        Company = NormalizeOptionalText(company, MaxCompanyLength, nameof(Company));
        JobTitle = NormalizeOptionalText(jobTitle, MaxJobTitleLength, nameof(JobTitle));

        var (normalizedFields, searchCustomFields) = ResolveCustomFields(customFields, schema);
        CustomFields = normalizedFields;
        LastModifiedAt = DateTime.UtcNow;

        AddDomainEvent(CreateContactUpdatedEvent(searchCustomFields));
    }

    public static Contact FromSearchDocument(ContactSearchDocument doc)
    {
        var customFields = new Dictionary<string, string>(StringComparer.Ordinal);
        if (doc.CustomFields is not null)
        {
            if (doc.CustomFields.Strings is not null)
            {
                foreach (var (key, value) in doc.CustomFields.Strings)
                {
                    customFields[key] = value;
                }
            }

            if (doc.CustomFields.Numbers is not null)
            {
                foreach (var (key, value) in doc.CustomFields.Numbers)
                {
                    customFields[key] = value.ToString(CultureInfo.InvariantCulture);
                }
            }

            if (doc.CustomFields.Dates is not null)
            {
                foreach (var (key, value) in doc.CustomFields.Dates)
                {
                    customFields[key] = value.ToString("O");
                }
            }

            if (doc.CustomFields.Booleans is not null)
            {
                foreach (var (key, value) in doc.CustomFields.Booleans)
                {
                    customFields[key] = value ? "true" : "false";
                }
            }
        }

        return new Contact
        {
            Id = doc.Id,
            TenantId = doc.TenantId,
            Email = !string.IsNullOrWhiteSpace(doc.Email) ? new EmailAddress(doc.Email) : null!,
            FirstName = doc.FirstName,
            LastName = doc.LastName,
            PhoneNumber = doc.PhoneNumber,
            Company = doc.Company,
            JobTitle = doc.JobTitle,
            CustomFields = customFields,
            CreatedAt = doc.CreatedAt,
            LastModifiedAt = doc.LastModifiedAt
        };
    }

    public ContactDeletedDomainEvent CreateDeletedEvent() =>
        new(
            TenantId,
            Id,
            Email.Value,
            FirstName,
            LastName,
            CreatedAt,
            LastModifiedAt,
            DateTime.UtcNow);

    private ContactCreatedDomainEvent CreateContactCreatedEvent(ContactCustomFieldsDocument? customFields) =>
        new(
            TenantId,
            Id,
            Email.Value,
            FirstName,
            LastName,
            PhoneNumber,
            Company,
            JobTitle,
            customFields ?? new ContactCustomFieldsDocument(),
            CreatedAt,
            LastModifiedAt,
            DateTime.UtcNow);

    private ContactUpdatedDomainEvent CreateContactUpdatedEvent(ContactCustomFieldsDocument? customFields) =>
        new(
            TenantId,
            Id,
            Email.Value,
            FirstName,
            LastName,
            PhoneNumber,
            Company,
            JobTitle,
            customFields ?? new ContactCustomFieldsDocument(),
            CreatedAt,
            LastModifiedAt,
            DateTime.UtcNow);

    private static string? NormalizeOptionalText(string? value, int maxLength, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new BadRequestException($"{fieldName} cannot exceed {maxLength} characters.");
        }

        return trimmed;
    }

    private static (Dictionary<string, string> NormalizedFields, ContactCustomFieldsDocument? SearchFields) ResolveCustomFields(
        IReadOnlyDictionary<string, string?>? customFields,
        ContactSchema? schema)
    {
        if (schema is not null)
        {
            return schema.ValidateAndNormalize(customFields);
        }

        if (customFields is { Count: > 0 })
        {
            throw new BadRequestException("No custom fields schema is defined for this tenant.");
        }

        return ([with(StringComparer.Ordinal)], null);
    }
}
