namespace InboxHero.ContactManagementApi.Features.Schema.Upsert;

public sealed record CustomFieldDefinitionDto(
    [Required] string Name,
    [Required] string DisplayName,
    [Required] ContactFieldType Type,
    bool IsRequired = false,
    string? ValidationRegex = null,
    string? ErrorMessage = null
);

public sealed record UpsertContactSchemaCommand(
    Guid TenantId,
    IReadOnlyList<CustomFieldDefinitionDto> Fields
) : IRequest<ContactSchema>;

public sealed class UpsertContactSchemaCommandHandler(
    ContactManagementDbContext dbContext,
    ElasticsearchClient esClient,
    ILogger<UpsertContactSchemaCommandHandler> logger)
    : IRequestHandler<UpsertContactSchemaCommand, ContactSchema>
{
    public async Task<ContactSchema> Handle(UpsertContactSchemaCommand request, CancellationToken cancellationToken)
    {
        var definitions = (request.Fields ?? [])
            .Select(f => new CustomFieldDefinition(
                f.Name,
                f.DisplayName,
                f.Type,
                f.IsRequired,
                f.ValidationRegex,
                f.ErrorMessage))
            .ToList();

        var schema = await dbContext.ContactSchemas
            .WithTenantPartitionKey(dbContext, request.TenantId)
            .FirstOrDefaultAsync(s => s.Id == request.TenantId && s.TenantId == request.TenantId, cancellationToken);

        if (schema is null)
        {
            schema = new ContactSchema(request.TenantId, definitions);
            await dbContext.ContactSchemas.AddAsync(schema, cancellationToken);
        }
        else
        {
            schema.ReplaceFields(definitions);
            dbContext.ContactSchemas.Update(schema);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        var tenantIndex = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(request.TenantId);
        try
        {
            var exists = await esClient.Indices.ExistsAsync(tenantIndex, cancellationToken);
            if (!exists.Exists)
            {
                var createResponse = await esClient.Indices.CreateAsync(tenantIndex, cancellationToken);
                if (!createResponse.IsValidResponse)
                {
                    logger.LogWarning(
                        "Could not pre-create Elasticsearch index {IndexName} for tenant {TenantId}: {DebugInfo}",
                        tenantIndex,
                        request.TenantId,
                        createResponse.DebugInformation);
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed ensuring Elasticsearch index {IndexName} for tenant {TenantId}.", tenantIndex, request.TenantId);
        }

        return schema;
    }
}
