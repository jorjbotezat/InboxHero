namespace InboxHero.ContactManagementApi.EventHandlers;

public sealed class ContactCreatedDomainEventHandler(
    ElasticsearchClient esClient,
    ILogger<ContactCreatedDomainEventHandler> logger)
    : IRequestHandler<ContactCreatedDomainEvent>
{
    public async Task Handle(ContactCreatedDomainEvent request, CancellationToken cancellationToken)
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
        logger.LogInformation("Indexed contact into {IndexName}. ContactId={ContactId} TenantId={TenantId}", indexName, doc.Id, doc.TenantId);
    }
}
