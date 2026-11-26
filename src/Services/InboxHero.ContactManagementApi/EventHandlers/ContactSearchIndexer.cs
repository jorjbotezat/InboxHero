namespace InboxHero.ContactManagementApi.EventHandlers;

internal static class ContactSearchIndexer
{
    internal static ContactSearchDocument CreateDocument(
        Guid tenantId,
        Guid id,
        string email,
        string? firstName,
        string? lastName,
        string? phoneNumber,
        string? company,
        string? jobTitle,
        ContactCustomFieldsDocument? customFields,
        DateTime createdAt,
        DateTime? lastModifiedAt) =>
        new()
        {
            TenantId = tenantId,
            Id = id,
            Email = email,
            FirstName = firstName,
            LastName = lastName,
            PhoneNumber = phoneNumber,
            Company = company,
            JobTitle = jobTitle,
            CustomFields = customFields ?? new ContactCustomFieldsDocument(),
            CreatedAt = createdAt,
            LastModifiedAt = lastModifiedAt
        };

    internal static async Task IndexAsync(
        ElasticsearchClient esClient,
        ContactSearchDocument doc,
        CancellationToken cancellationToken)
    {
        var indexName = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(doc.TenantId);

        var response = await esClient.IndexAsync(
            doc,
            i => i.Index(indexName)
                  .Id(ContactSearchDocument.ComposeEsId(doc.TenantId, doc.Id)),
            cancellationToken);

        if (!response.IsValidResponse)
        {
            throw new InvalidOperationException(response.DebugInformation);
        }
    }
}
