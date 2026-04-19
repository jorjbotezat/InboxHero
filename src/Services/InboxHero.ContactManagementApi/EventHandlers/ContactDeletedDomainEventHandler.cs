namespace InboxHero.ContactManagementApi.EventHandlers;

public sealed class ContactDeletedDomainEventHandler(
    ElasticsearchClient esClient,
    ILogger<ContactDeletedDomainEventHandler> logger)
    : IRequestHandler<ContactDeletedDomainEvent>
{
    public async Task Handle(ContactDeletedDomainEvent request, CancellationToken cancellationToken)
    {
        var esId = ContactSearchDocument.ComposeEsId(request.TenantId, request.Id);

        var deleteResponse = await esClient.DeleteAsync<ContactSearchDocument>(
            esId,
            d => d.Index(ContactEventIndex.IndexNameConst),
            cancellationToken);

        if (deleteResponse.Result == Result.NotFound)
        {
            logger.LogInformation("Contact already absent (idempotent). ContactId={ContactId} TenantId={TenantId}", request.Id, request.TenantId);
            return;
        }

        if (!deleteResponse.IsValidResponse)
        {
            throw new Exception(deleteResponse.DebugInformation);
        }

        logger.LogInformation("Deleted contact. ContactId={ContactId} TenantId={TenantId}", request.Id, request.TenantId);
    }
}
