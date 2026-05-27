using InboxHero.ContactManagement.Domain.ContactSchemaAggregate;

namespace InboxHero.ContactManagementApi.Features.Contacts.Update;

public sealed record UpdateContactCommand(
    Guid TenantId,
    Guid Id,
    string? FirstName,
    string? LastName,
    string? PhoneNumber,
    string? Company,
    string? JobTitle,
    Dictionary<string, string?>? CustomFields
) : IRequest<Contact>;

public sealed class UpdateContactCommandHandler(ContactManagementDbContext dbContext) : IRequestHandler<UpdateContactCommand, Contact>
{
    public async Task<Contact> Handle(UpdateContactCommand request, CancellationToken cancellationToken)
    {
        var contact = await dbContext.Contacts.FindAsync([request.Id, request.TenantId], cancellationToken)
            ?? throw new NotFoundException($"Contact with ID {request.Id} not found.");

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

        contact.Update(
            request.FirstName,
            request.LastName,
            request.PhoneNumber,
            request.Company,
            request.JobTitle,
            request.CustomFields);

        dbContext.Contacts.Update(contact);
        await dbContext.SaveChangesAsync(cancellationToken);

        return contact;
    }
}
