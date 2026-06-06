namespace InboxHero.ContactManagementApi.EventHandlers;
public sealed class ContactCreatedDomainEventHandler(
    ElasticsearchClient esClient,
    ILogger<ContactCreatedDomainEventHandler> logger)
    : IRequestHandler<ContactCreatedIntegrationEvent>
{
    public async Task Handle(ContactCreatedIntegrationEvent request, CancellationToken cancellationToken)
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
            CustomFields = request.CustomFields,
            CreatedAt = request.CreatedAt,
            LastModifiedAt = request.LastModifiedAt
        };

        var response = await esClient.IndexAsync(
            doc,
            i => i.Index(ContactEventIndex.IndexNameConst)
                  .Id(ContactSearchDocument.ComposeEsId(doc.TenantId, doc.Id)),
            cancellationToken);

        if (!response.IsValidResponse)
        {
            throw new Exception(response.DebugInformation);
        }

        logger.LogInformation("Indexed contact. ContactId={ContactId} TenantId={TenantId}", doc.Id, doc.TenantId);
    }
}
