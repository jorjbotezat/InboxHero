namespace InboxHero.ContactManagementApi.EventHandlers;

public class ContactUpdatedDomainEventHandler(ElasticsearchClient esClient, ILogger<ContactUpdatedDomainEventHandler> logger) : IRequestHandler<ContactUpdatedDomainEvent>
{
    public async Task Handle(ContactUpdatedDomainEvent request, CancellationToken cancellationToken)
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

        var indexResponse = await esClient.IndexAsync(
         contactEventPayload.Contact,
         i => i.Index(ContactEventIndex.IndexNameConst).Id(contactEventPayload.ElastisearchId),
         cancellationToken);

        if (!indexResponse.IsValidResponse)
        {
            throw new Exception(indexResponse.DebugInformation);
        }

        logger.LogInformation(
            "Upserted contact into index. ContactId={ContactId}, TenantId={TenantId}",
            contactEventPayload.Contact.Id, contactEventPayload.Contact.TenantId);
    }
}
