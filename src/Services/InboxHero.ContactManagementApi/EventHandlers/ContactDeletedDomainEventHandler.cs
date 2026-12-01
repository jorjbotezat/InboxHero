namespace InboxHero.ContactManagementApi.EventHandlers;

public sealed class ContactDeletedDomainEventHandler(
    ElasticsearchClient esClient,
    ILogger<ContactDeletedDomainEventHandler> logger)
    : IRequestHandler<ContactDeletedDomainEvent>
{
    public async Task Handle(ContactDeletedDomainEvent request, CancellationToken cancellationToken)
    {
        var esId = ContactSearchDocument.ComposeEsId(request.TenantId, request.Id);
        var indexName = ResourceNames.ElasticsearchIndex.GetTenantContactsIndex(request.TenantId);

        var deleteResponse = await esClient.DeleteAsync<ContactSearchDocument>(
            esId,
            d => d.Index(indexName),
            cancellationToken);

        if (deleteResponse.Result == Result.NotFound || deleteResponse.ApiCallDetails.HttpStatusCode == 404)
        {
            logger.LogInformation("Contact already absent (idempotent). ContactId={ContactId} TenantId={TenantId}", request.Id, request.TenantId);
            return;
        }

        if (!deleteResponse.IsValidResponse)
        {
            throw new InvalidOperationException(deleteResponse.DebugInformation);
        }

        logger.LogInformation("Deleted contact from {IndexName}. ContactId={ContactId} TenantId={TenantId}", indexName, request.Id, request.TenantId);
    }
}
