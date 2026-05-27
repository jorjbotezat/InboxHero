using InboxHero.ContactManagement.Domain.ContactSchemaAggregate;

namespace InboxHero.ContactManagement.Features.Contacts.Schema;

public sealed record CreateContactSchemaCommand(
    Guid TenantId,
    List<FieldDefinitionRequest> FieldDefinitions
) : IRequest<ContactSchema>;

public sealed class CreateContactSchemaCommandHandler(ContactManagementDbContext dbContext)
    : IRequestHandler<CreateContactSchemaCommand, ContactSchema>
{
    public async Task<ContactSchema> Handle(CreateContactSchemaCommand request, CancellationToken cancellationToken)
    {
        var existing = await dbContext.ContactSchemas
            .FirstOrDefaultAsync(s => s.TenantId == request.TenantId, cancellationToken);

        if (existing is not null)
        {
            throw new ConflictException("A contact schema already exists for this tenant. Use PUT to update it.");
        }

        var fieldDefs = request.FieldDefinitions
            .Select(f => new FieldDefinition(f.Name, f.Type, f.IsRequired, f.ValidationRegex, f.ErrorMessage));

        var schema = new ContactSchema(request.TenantId, fieldDefs);

        await dbContext.ContactSchemas.AddAsync(schema, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        return schema;
    }
}
