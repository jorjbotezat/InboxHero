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
        if (request.TenantId.Length != 16)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "TenantId must be a 16-byte GUID."));
        }

        var tenantId = new Guid(request.TenantId.ToByteArray());

        var contacts = dbContext.Contacts
            .AsNoTracking()
            .Where(c => c.TenantId == tenantId)
            .AsAsyncEnumerable();

        var idBuffer = new byte[16];

        await foreach (var contact in contacts.WithCancellation(context.CancellationToken))
        {
            var emailValue = contact.Email?.Value;
            if (string.IsNullOrWhiteSpace(emailValue))
            {
                // Logic check: A contact without an email is invalid in our domain, 
                // but we skip it here to avoid crashing the entire sync stream.
                continue; 
            }

            var response = new ContactResponse
            {
                Email = emailValue,
                FirstName = contact.FirstName,
                LastName = contact.LastName
            };

            if (!contact.Id.TryWriteBytes(idBuffer))
            {
                throw new InvalidOperationException($"Failed to serialize contact ID {contact.Id}");
            }

            response.Id = ByteString.CopyFrom(idBuffer);

            if (!contact.TenantId.TryWriteBytes(idBuffer))
            {
                throw new InvalidOperationException($"Failed to serialize tenant ID {contact.TenantId} for contact {contact.Id}");
            }

            response.TenantId = ByteString.CopyFrom(idBuffer);

            await responseStream.WriteAsync(response);
        }
    }
}
