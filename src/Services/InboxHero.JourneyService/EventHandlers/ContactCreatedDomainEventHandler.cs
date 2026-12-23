namespace InboxHero.JourneyService.EventHandlers;

public sealed class ContactCreatedDomainEventHandler(
    JourneyDbContext dbContext,
    IJourneyEnrollmentRunner runner,
    SegmentTriggerMatcher segmentMatcher) : IRequestHandler<ContactCreatedDomainEvent>
{
    public async Task Handle(ContactCreatedDomainEvent request, CancellationToken cancellationToken)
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

        var activeJourneys = await dbContext.Journeys
            .AsNoTracking()
            .Where(j => j.TenantId == request.TenantId && j.Status == JourneyStatus.Active && j.ActiveVersionNumber != null)
            .ToListAsync(cancellationToken);

        if (activeJourneys.Count > 0)
        {
            var journeyIds = activeJourneys.Select(j => j.Id).ToList();
            var versions = await dbContext.JourneyVersions
                .AsNoTracking()
                .Where(v =>
                    v.TenantId == request.TenantId &&
                    v.TriggerType == JourneyTriggerType.ContactCreated &&
                    journeyIds.Contains(v.JourneyId))
                .ToListAsync(cancellationToken);

            foreach (var journey in activeJourneys)
            {
                var version = versions.FirstOrDefault(v =>
                    v.JourneyId == journey.Id && v.VersionNumber == journey.ActiveVersionNumber);
                if (version is not null)
                {
                    await runner.TryEnrollAndRunAsync(journey, version, contact, cancellationToken);
                }
            }
        }

        await segmentMatcher.EvaluateForContactAsync(contact, behavioralOnly: false, cancellationToken);
    }
}
