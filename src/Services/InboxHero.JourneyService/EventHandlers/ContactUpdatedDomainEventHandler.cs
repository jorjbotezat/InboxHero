namespace InboxHero.JourneyService.EventHandlers;

public sealed class ContactUpdatedDomainEventHandler(
    SegmentTriggerMatcher segmentMatcher) : IRequestHandler<ContactUpdatedDomainEvent>
{
    public Task Handle(ContactUpdatedDomainEvent request, CancellationToken cancellationToken)
    {
        var contact = new ContactSearchDocument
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

        return segmentMatcher.EvaluateForContactAsync(contact, behavioralOnly: false, cancellationToken);
    }
}
