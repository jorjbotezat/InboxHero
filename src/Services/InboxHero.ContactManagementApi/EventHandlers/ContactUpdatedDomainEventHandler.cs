namespace InboxHero.ContactManagementApi.EventHandlers;

public sealed class ContactUpdatedDomainEventHandler(
    ElasticsearchClient esClient,
    ILogger<ContactUpdatedDomainEventHandler> logger)
    : IRequestHandler<ContactUpdatedDomainEvent>
{
    public async Task Handle(ContactUpdatedDomainEvent request, CancellationToken cancellationToken)
    {
        var doc = ContactSearchIndexer.CreateDocument(
            request.TenantId,
            request.Id,
            request.Email,
            request.FirstName,
            request.LastName,
            request.PhoneNumber,
            request.Company,
            request.JobTitle,
            request.CustomFields,
            request.CreatedAt,
            request.LastModifiedAt);

        await ContactSearchIndexer.IndexAsync(esClient, doc, cancellationToken);

        var indexName = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(doc.TenantId);
        logger.LogInformation("Upserted contact into {IndexName}. ContactId={ContactId} TenantId={TenantId}", indexName, doc.Id, doc.TenantId);
    }
}
