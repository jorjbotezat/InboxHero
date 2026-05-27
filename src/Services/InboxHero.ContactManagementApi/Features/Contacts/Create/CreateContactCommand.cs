using InboxHero.ContactManagement.Domain.ContactSchemaAggregate;

namespace InboxHero.ContactManagement.Features.Contacts.Create;

public sealed record CreateContactCommand(
    Guid TenantId,
    string Email,
    string? FirstName,
    string? LastName,
    string? PhoneNumber,
    string? Company,
    string? JobTitle,
    Dictionary<string, string?>? CustomFields
) : IRequest<Contact>;

public sealed class CreateContactCommandHandler(ContactManagementDbContext dbContext) : IRequestHandler<CreateContactCommand, Contact>
{
    public async Task<Contact> Handle(CreateContactCommand request, CancellationToken cancellationToken)
    {
        var schema = await dbContext.ContactSchemas
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == request.TenantId, cancellationToken);

        if (request.CustomFields is not null)
        {
            if (request.CustomFields.Count > 50)
            {
                throw new InboxHero.Shared.Exceptions.ValidationException("customFields", "A contact cannot have more than 50 custom fields.");
            }

            foreach (var (key, value) in request.CustomFields)
            {
                if (key.Length > 50)
                {
                    throw new InboxHero.Shared.Exceptions.ValidationException("customFields", $"Custom field key '{key}' exceeds the maximum length of 50 characters.");
                }

                if (value?.Length > 1000)
                {
                    throw new InboxHero.Shared.Exceptions.ValidationException("customFields", $"Custom field value for '{key}' exceeds the maximum length of 1000 characters.");
                }
            }
        }

        if (schema is not null)
        {
            var provided = request.CustomFields ?? new Dictionary<string, string?>();
            var errors = new List<string>();

            var unknownKeys = provided.Keys
                .Where(k => !schema.FieldDefinitions.Any(f => f.Name.Equals(k, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            if (unknownKeys.Count > 0)
            {
                errors.Add($"Unknown custom fields: {string.Join(", ", unknownKeys)}.");
            }

            foreach (var field in schema.FieldDefinitions.Where(f => f.IsRequired))
            {
                if (!provided.TryGetValue(field.Name, out var value) || string.IsNullOrWhiteSpace(value))
                {
                    errors.Add(field.ErrorMessage ?? $"Field '{field.Name}' is required.");
                }
            }

            foreach (var (key, value) in provided)
            {
                var fieldDef = schema.FieldDefinitions.FirstOrDefault(f => f.Name.Equals(key, StringComparison.OrdinalIgnoreCase));
                if (fieldDef != default && !fieldDef.Validate(value, out var fieldError))
                {
                    errors.Add(fieldError!);
                }
            }

            if (errors.Count > 0)
            {
                throw new InboxHero.Shared.Exceptions.ValidationException("customFields", string.Join("; ", errors));
            }
        }

        var contact = new Contact(
            tenantId: request.TenantId,
            email: new(request.Email),
            firstName: request.FirstName,
            lastName: request.LastName,
            phoneNumber: request.PhoneNumber,
            company: request.Company,
            jobTitle: request.JobTitle,
            customFields: request.CustomFields
        );

        await dbContext.Contacts.AddAsync(contact, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        return contact;
    }
}
