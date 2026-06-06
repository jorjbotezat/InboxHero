namespace InboxHero.ContactManagementApi.EventHandlers;

public sealed class ContactUpdatedDomainEventHandler(
    ElasticsearchClient esClient,
    ILogger<ContactUpdatedDomainEventHandler> logger)
    : IRequestHandler<ContactUpdatedIntegrationEvent>
{
    public async Task Handle(ContactUpdatedIntegrationEvent request, CancellationToken cancellationToken)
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

        logger.LogInformation("Upserted contact. ContactId={ContactId} TenantId={TenantId}", doc.Id, doc.TenantId);
    }
}
