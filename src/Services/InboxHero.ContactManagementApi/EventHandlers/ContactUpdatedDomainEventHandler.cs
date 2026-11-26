namespace InboxHero.ContactManagementApi.EventHandlers;

public sealed class ContactUpdatedDomainEventHandler(
    ElasticsearchClient esClient,
    ILogger<ContactUpdatedDomainEventHandler> logger)
    : IRequestHandler<ContactUpdatedDomainEvent>
{
    public async Task Handle(ContactUpdatedDomainEvent request, CancellationToken cancellationToken)
    {
        var doc = new ContactSearchDocument
        {
            TenantId = request.TenantId,
            Id = request.Id,
            Email = request.Email,
            FirstName = request.FirstName,
            LastName = request.LastName,
            PhoneNumber = request.PhoneNumber,
            Company = request.Company,
            JobTitle = request.JobTitle,
            CustomFields = request.CustomFields ?? new ContactCustomFieldsDocument(),
            CreatedAt = request.CreatedAt,
            LastModifiedAt = request.LastModifiedAt
        };

        var indexName = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(request.TenantId);

        var response = await esClient.IndexAsync(
            doc,
            i => i.Index(indexName)
                  .Id(ContactSearchDocument.ComposeEsId(doc.TenantId, doc.Id)),
            cancellationToken);

        if (!response.IsValidResponse)
        {
            throw new InvalidOperationException(response.DebugInformation);
        }

        logger.LogInformation("Upserted contact into {IndexName}. ContactId={ContactId} TenantId={TenantId}", indexName, doc.Id, doc.TenantId);
    }
}
