namespace InboxHero.ContactManagementApi.EventHandlers;

public class ContactDeletedDomainEventHandler(ElasticsearchClient esClient, ILogger<ContactDeletedDomainEventHandler> logger) : IRequestHandler<ContactDeletedDomainEvent>
{
    public async Task Handle(ContactDeletedDomainEvent request, CancellationToken cancellationToken)
    {
        var contactPayload = new ContactElasticSearchDocument()
        {
            CreatedAt = request.CreatedAt,
            Email = request.Email,
            FirstName = request.FirstName,
            Id = request.Id,
            LastModifiedAt = request.LastModifiedAt,
            LastName = request.LastName,
            TenantId = request.TenantId
        };

        var contactEventPayload = new ContactEventPayload
        {
            Contact = contactPayload
        };

        var deleteResponse = await esClient.DeleteAsync<ContactElasticSearchDocument>(
            contactEventPayload.ElastisearchId,
            d => d.Index(ContactEventIndex.IndexNameConst),
            cancellationToken);

        if (deleteResponse.Result == Result.NotFound)
        {
            logger.LogInformation(
                "Contact already absent in index (idempotent delete). ContactId={ContactId}, TenantId={TenantId}",
                contactEventPayload.Contact.Id, contactEventPayload.Contact.TenantId);
            return;
        }

        if (!deleteResponse.IsValidResponse)
        {
            throw new Exception(deleteResponse.DebugInformation);
        }

        logger.LogInformation(
            "Deleted contact from index. ContactId={ContactId}, TenantId={TenantId}",
            contactEventPayload.Contact.Id, contactEventPayload.Contact.TenantId);
    }
}
