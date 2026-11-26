using System.Globalization;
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

        var schema = await dbContext.ContactSchemas
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, context.CancellationToken);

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

            var response = MapToContactResponse(contact, emailValue, schema, idBuffer);
            await responseStream.WriteAsync(response, context.CancellationToken);
        }
    }

    private static ContactResponse MapToContactResponse(
        Contact contact,
        string emailValue,
        ContactSchema? schema,
        byte[] idBuffer)
    {
        var response = new ContactResponse
        {
            Email = emailValue,
            CreatedAt = contact.CreatedAt.ToString("O", CultureInfo.InvariantCulture)
        };

        PopulateScalarFields(response, contact);
        PopulateCustomFields(response, contact, schema);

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
        return response;
    }

    private static void PopulateScalarFields(
        ContactResponse response,
        Contact contact)
    {
        if (contact.FirstName is not null)
        {
            response.FirstName = contact.FirstName;
        }

        if (contact.LastName is not null)
        {
            response.LastName = contact.LastName;
        }

        if (contact.PhoneNumber is not null)
        {
            response.PhoneNumber = contact.PhoneNumber;
        }

        if (contact.Company is not null)
        {
            response.Company = contact.Company;
        }

        if (contact.JobTitle is not null)
        {
            response.JobTitle = contact.JobTitle;
        }

        if (contact.LastModifiedAt.HasValue)
        {
            response.LastModifiedAt = contact.LastModifiedAt.Value.ToString("O", CultureInfo.InvariantCulture);
        }
    }

    private static void PopulateCustomFields(
        ContactResponse response,
        Contact contact,
        ContactSchema? schema)
    {
        if (schema is null || contact.CustomFields is not { Count: > 0 })
        {
            return;
        }

        var projected = schema.ProjectToSearchFields(contact.CustomFields);
        foreach (var (k, v) in projected.Strings)
        {
            response.CustomStringFields[k] = v;
        }

        foreach (var (k, v) in projected.Numbers)
        {
            response.CustomNumberFields[k] = v;
        }

        foreach (var (k, v) in projected.Dates)
        {
            response.CustomDateFields[k] = v.ToString("O", CultureInfo.InvariantCulture);
        }

        foreach (var (k, v) in projected.Booleans)
        {
            response.CustomBooleanFields[k] = v;
        }
    }
}
