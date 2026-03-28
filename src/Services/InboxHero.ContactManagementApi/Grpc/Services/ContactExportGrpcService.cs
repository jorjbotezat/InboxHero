using Grpc.Core;
using Google.Protobuf;
using Microsoft.EntityFrameworkCore;
using InboxHero.ContactManagementApi.Infrastructure.DbContexts;

namespace InboxHero.ContactManagementApi.Grpc.Services;

public sealed class ContactExportGrpcService(ContactManagementDbContext dbContext) : ContactExport.ContactExportBase
{
    public override async Task<TenantsResponse> GetTenants(GetTenantsRequest request, ServerCallContext context)
    {
        var tenantIds = await dbContext.Contacts
            .AsNoTracking()
            .Select(c => c.TenantId)
            .Distinct()
            .ToListAsync(context.CancellationToken);

        var response = new TenantsResponse();
        foreach (var id in tenantIds)
        {
            response.TenantIds.Add(ByteString.CopyFrom(id.ToByteArray()));
        }

        return response;
    }

    public override async Task StreamContacts(
        StreamContactsRequest request, 
        IServerStreamWriter<ContactResponse> responseStream, 
        ServerCallContext context)
    {
        var tenantId = new Guid(request.TenantId.ToByteArray());

        var contacts = dbContext.Contacts
            .AsNoTracking()
            .Where(c => c.TenantId == tenantId)
            .AsAsyncEnumerable();

        var idBuffer = new byte[16];

        await foreach (var contact in contacts.WithCancellation(context.CancellationToken))
        {
            var response = new ContactResponse
            {
                Email = contact.Email.Value,
                FirstName = contact.FirstName,
                LastName = contact.LastName
            };

            if (contact.Id.TryWriteBytes(idBuffer))
                response.Id = ByteString.CopyFrom(idBuffer);

            if (contact.TenantId.TryWriteBytes(idBuffer))
                response.TenantId = ByteString.CopyFrom(idBuffer);

            await responseStream.WriteAsync(response);
        }
    }
}
