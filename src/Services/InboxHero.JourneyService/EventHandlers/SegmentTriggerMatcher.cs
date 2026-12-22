namespace InboxHero.JourneyService.EventHandlers;

public sealed class SegmentTriggerMatcher(
    JourneyDbContext dbContext,
    IJourneyExternalClients externalClients,
    IJourneyEnrollmentRunner runner,
    ILogger<SegmentTriggerMatcher> logger)
{
    public async Task EvaluateForContactAsync(
        ContactSearchDocument contact,
        bool behavioralOnly,
        CancellationToken cancellationToken)
    {
        var activeJourneys = await LoadActiveSegmentJourneysAsync(contact.TenantId, cancellationToken);
        foreach (var (journey, version) in activeJourneys)
        {
            if (!version.TriggerSegmentId.HasValue)
            {
                continue;
            }

            try
            {
                var criteria = await externalClients.GetSegmentCriteriaAsync(
                    contact.TenantId, version.TriggerSegmentId.Value, cancellationToken);
                if (criteria is null)
                {
                    continue;
                }

                if (behavioralOnly && !ContactCriteriaEvaluator.ContainsBehavioralCriteria(criteria))
                {
                    continue;
                }

                var matched = await ContactCriteriaEvaluator.EvaluateAsync(
                    contact,
                    criteria,
                    (op, val, ct) => EvaluateBehavioralAsync(contact.TenantId, contact.Id, op, val, ct),
                    cancellationToken);

                if (matched)
                {
                    await runner.TryEnrollAndRunAsync(journey, version, contact, cancellationToken);
                }
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(
                    ex,
                    "Failed to evaluate SegmentMatched trigger for JourneyId={JourneyId} ContactId={ContactId}",
                    journey.Id, contact.Id);
            }
        }
    }

    private async Task<List<(Journey Journey, JourneyVersion Version)>> LoadActiveSegmentJourneysAsync(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var journeys = await dbContext.Journeys
            .AsNoTracking()
            .Where(j => j.TenantId == tenantId && j.Status == JourneyStatus.Active && j.ActiveVersionNumber != null)
            .ToListAsync(cancellationToken);

        if (journeys.Count == 0)
        {
            return [];
        }

        var journeyIds = journeys.Select(j => j.Id).ToList();
        var versions = await dbContext.JourneyVersions
            .AsNoTracking()
            .Where(v =>
                v.TenantId == tenantId &&
                v.TriggerType == JourneyTriggerType.SegmentMatched &&
                journeyIds.Contains(v.JourneyId))
            .ToListAsync(cancellationToken);

        List<(Journey, JourneyVersion)> result = [];
        foreach (var journey in journeys)
        {
            var version = versions.FirstOrDefault(v =>
                v.JourneyId == journey.Id && v.VersionNumber == journey.ActiveVersionNumber);
            if (version is not null)
            {
                result.Add((journey, version));
            }
        }

        return result;
    }

    private async ValueTask<bool> EvaluateBehavioralAsync(
        Guid tenantId,
        Guid contactId,
        SegmentCriteriaOperation operation,
        string value,
        CancellationToken cancellationToken)
    {
        var parts = value.Split(':', 2);
        if (!Guid.TryParse(parts[0], out var campaignId))
        {
            return false;
        }

        Guid? linkId = parts.Length == 2 && Guid.TryParse(parts[1], out var parsedLink) ? parsedLink : null;
        var (checkType, negate) = operation switch
        {
            SegmentCriteriaOperation.HasOpenedCampaign => (EngagementCheckType.EmailOpened, false),
            SegmentCriteriaOperation.HasNotOpenedCampaign => (EngagementCheckType.EmailOpened, true),
            SegmentCriteriaOperation.HasClickedLink => (EngagementCheckType.LinkClicked, false),
            SegmentCriteriaOperation.HasNotClickedLink => (EngagementCheckType.LinkClicked, true),
            SegmentCriteriaOperation.HasClickedSpecificLink => (EngagementCheckType.SpecificLinkClicked, false),
            SegmentCriteriaOperation.HasNotClickedSpecificLink => (EngagementCheckType.SpecificLinkClicked, true),
            _ => (EngagementCheckType.EmailSent, false)
        };

        var matched = await externalClients.CheckContactsEngagementAsync(
            tenantId, campaignId, [contactId], checkType, linkId, cancellationToken);
        var hasEngagement = matched.Contains(contactId);
        return negate ? !hasEngagement : hasEngagement;
    }
}
