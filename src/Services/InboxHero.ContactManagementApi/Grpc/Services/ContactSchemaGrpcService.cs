namespace InboxHero.ContactManagementApi.Grpc.Services;

public sealed class ContactSchemaGrpcService(ContactManagementDbContext dbContext)
    : ContactSchemaGrpc.ContactSchemaGrpcBase
{
    public override async Task<GetContactSchemaGrpcResponse> GetContactSchema(
        GetContactSchemaGrpcRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.TenantId, out var tenantId) || tenantId == Guid.Empty)
        {
            throw new RpcException(new GrpcStatus(StatusCode.InvalidArgument, "A valid non-empty tenant_id is required."));
        }

        var query = dbContext.ContactSchemas.AsNoTracking();
        if (dbContext.Database.IsCosmos())
        {
            query = query.WithPartitionKey(tenantId);
        }

        var schema = await query.FirstOrDefaultAsync(s => s.TenantId == tenantId, context.CancellationToken);

        var response = new GetContactSchemaGrpcResponse();
        if (schema is null)
        {
            return response;
        }

        response.Fields.AddRange(schema.Fields.Select(static field => new CustomFieldSchemaItem
        {
            Name = field.Name,
            DisplayName = field.DisplayName,
            FieldType = field.Type.ToString(),
            IsRequired = field.IsRequired
        }));

        return response;
    }
}
