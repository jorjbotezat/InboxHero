namespace InboxHero.JourneyService.EventHandlers;

public sealed class CampaignCompletedDomainEventHandler(
    JourneyDbContext dbContext,
    IJourneyExternalClients externalClients,
    IJourneyEnrollmentRunner runner,
    ILogger<CampaignCompletedDomainEventHandler> logger) : IRequestHandler<CampaignCompletedDomainEvent>
{
    private const int LookupChunkSize = 200;

    public async Task Handle(CampaignCompletedDomainEvent request, CancellationToken cancellationToken)
    {
        var activeJourneys = await dbContext.Journeys
            .AsNoTracking()
            .Where(j => j.TenantId == request.TenantId && j.Status == JourneyStatus.Active && j.ActiveVersionNumber != null)
            .ToListAsync(cancellationToken);

        if (activeJourneys.Count == 0)
        {
            return;
        }

        var journeyIds = activeJourneys.Select(j => j.Id).ToList();
        var matchingVersions = await dbContext.JourneyVersions
            .AsNoTracking()
            .Where(v =>
                v.TenantId == request.TenantId &&
                v.TriggerType == JourneyTriggerType.CampaignCompleted &&
                v.TriggerCampaignId == request.Id &&
                journeyIds.Contains(v.JourneyId))
            .ToListAsync(cancellationToken);

        var targets = activeJourneys
            .Select(j => (Journey: j, Version: matchingVersions.FirstOrDefault(v => v.JourneyId == j.Id && v.VersionNumber == j.ActiveVersionNumber)))
            .Where(x => x.Version is not null)
            .ToList();

        if (targets.Count == 0)
        {
            return;
        }

        List<Guid> chunk = [with(capacity: LookupChunkSize)];
        await foreach (var contactId in externalClients.StreamDeliveredCampaignContactsAsync(
            request.TenantId, request.Id, cancellationToken))
        {
            chunk.Add(contactId);
            if (chunk.Count >= LookupChunkSize)
            {
                await EnrollChunkAsync(request.TenantId, chunk, targets, cancellationToken);
                chunk.Clear();
            }
        }

        if (chunk.Count > 0)
        {
            await EnrollChunkAsync(request.TenantId, chunk, targets, cancellationToken);
        }

        logger.LogInformation(
            "Processed CampaignCompleted trigger for CampaignId={CampaignId} across {Count} journey(s)",
            request.Id, targets.Count);
    }

    private async Task EnrollChunkAsync(
        Guid tenantId,
        List<Guid> contactIds,
        List<(Journey Journey, JourneyVersion? Version)> targets,
        CancellationToken cancellationToken)
    {
        var contacts = await externalClients.GetContactsByIdsAsync(tenantId, contactIds, cancellationToken);
        foreach (var contact in contacts.Values)
        {
            foreach (var (journey, version) in targets)
            {
                await runner.TryEnrollAndRunAsync(journey, version!, contact, cancellationToken);
            }
        }
    }
}
