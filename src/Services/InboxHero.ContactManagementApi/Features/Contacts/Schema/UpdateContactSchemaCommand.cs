using InboxHero.ContactManagement.Domain.ContactSchemaAggregate;

namespace InboxHero.ContactManagement.Features.Contacts.Schema;

public sealed record UpdateContactSchemaCommand(
    Guid TenantId,
    List<FieldDefinitionRequest> FieldDefinitions
) : IRequest<ContactSchema>;

public sealed class UpdateContactSchemaCommandHandler(ContactManagementDbContext dbContext)
    : IRequestHandler<UpdateContactSchemaCommand, ContactSchema>
{
    public async Task<ContactSchema> Handle(UpdateContactSchemaCommand request, CancellationToken cancellationToken)
    {
        var fieldDefs = request.FieldDefinitions
            .Select(f => new FieldDefinition(f.Name, f.Type, f.IsRequired, f.ValidationRegex, f.ErrorMessage));

        var schema = await dbContext.ContactSchemas
            .FirstOrDefaultAsync(s => s.TenantId == request.TenantId, cancellationToken);

        if (schema is null)
        {
            schema = new ContactSchema(request.TenantId, fieldDefs);
            await dbContext.ContactSchemas.AddAsync(schema, cancellationToken);
        }
        else
        {
            schema.UpdateFieldDefinitions(fieldDefs);
            dbContext.ContactSchemas.Update(schema);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return schema;
    }
}
