namespace InboxHero.ContactManagementApi.Grpc.Services;

public sealed class ContactLookupGrpcService(ContactManagementDbContext dbContext)
    : ContactLookupService.ContactLookupServiceBase
{
    public override async Task<GetContactsByIdsResponse> GetContactsByIds(
        GetContactsByIdsRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.TenantId, out var tenantId) || tenantId == Guid.Empty)
        {
            throw new RpcException(new GrpcStatus(StatusCode.InvalidArgument, "Invalid tenant_id."));
        }

        var contactIds = ParseContactIds(request.ContactIds);
        var response = new GetContactsByIdsResponse();
        if (contactIds.Count == 0)
        {
            return response;
        }

        var schema = await dbContext.ContactSchemasForTenant(tenantId)
            .AsNoTracking()
            .FirstOrDefaultAsync(context.CancellationToken);

        var contacts = await dbContext.ContactsForTenant(tenantId)
            .AsNoTracking()
            .Where(c => contactIds.Contains(c.Id))
            .ToListAsync(context.CancellationToken);

        foreach (var contact in contacts)
        {
            if (string.IsNullOrWhiteSpace(contact.Email?.Value))
            {
                continue;
            }

            var doc = BuildSearchDocument(contact, schema);
            response.Contacts.Add(new ContactLookupItem
            {
                ContactId = contact.Id.ToString(),
                ContactJson = JsonSerializer.Serialize(doc, SharedContractsJsonContext.Default.ContactSearchDocument)
            });
        }

        return response;
    }

    private static ContactSearchDocument BuildSearchDocument(Contact contact, ContactSchema? schema)
    {
        var customFields = schema is not null && contact.CustomFields is { Count: > 0 }
            ? schema.ProjectToSearchFields(contact.CustomFields)
            : new ContactCustomFieldsDocument();

        return new ContactSearchDocument
        {
            TenantId = contact.TenantId,
            Id = contact.Id,
            Email = contact.Email.Value,
            FirstName = contact.FirstName,
            LastName = contact.LastName,
            PhoneNumber = contact.PhoneNumber,
            Company = contact.Company,
            JobTitle = contact.JobTitle,
            CustomFields = customFields,
            CreatedAt = contact.CreatedAt,
            LastModifiedAt = contact.LastModifiedAt
        };
    }

    private static List<Guid> ParseContactIds(IEnumerable<string> rawIds)
    {
        HashSet<Guid> parsedIds = [];
        foreach (var raw in rawIds)
        {
            if (Guid.TryParse(raw, out var id) && id != Guid.Empty)
            {
                parsedIds.Add(id);
            }
        }

        return [.. parsedIds];
    }
}
