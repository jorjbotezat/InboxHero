using Microsoft.Data.SqlClient;

namespace InboxHero.CampaignService.EventHandlers;

public sealed class ContactJourneyTriggerEventHandler(
    CampaignDbContext dbContext,
    EvaluateContactService.EvaluateContactServiceClient evaluateContactClient,
    ILogger<ContactJourneyTriggerEventHandler> logger)
    : IRequestHandler<ContactCreatedIntegrationEvent>,
      IRequestHandler<ContactUpdatedIntegrationEvent>
{
    public async Task Handle(ContactCreatedIntegrationEvent request, CancellationToken cancellationToken) =>
        await HandleAsync(
            tenantId: request.TenantId,
            contactId: request.Id,
            buildInstance: journey => journey.CreateJourneyInstance(request),
            cancellationToken: cancellationToken);

    public async Task Handle(ContactUpdatedIntegrationEvent request, CancellationToken cancellationToken) =>
        await HandleAsync(
            tenantId: request.TenantId,
            contactId: request.Id,
            buildInstance: journey => journey.CreateJourneyInstance(request),
            cancellationToken: cancellationToken);

    private async Task HandleAsync(
        Guid tenantId,
        Guid contactId,
        Func<AutomationJourney, JourneyInstance> buildInstance,
        CancellationToken cancellationToken)
    {
        var journeys = await dbContext.AutomationJourneys
            .Where(j => j.TenantId == tenantId && j.Status == JourneyStatus.Active)
            .ToListAsync(cancellationToken);

        foreach (var journey in journeys)
        {
            var hasInstance = await dbContext.JourneyInstances
                .AsNoTracking()
                .AnyAsync(ji => ji.TenantId == tenantId && ji.JourneyId == journey.Id && ji.ContactId == contactId, cancellationToken);
            if (hasInstance)
            {
                continue;
            }

            var evaluation = await evaluateContactClient.EvaluateContactAsync(
                new EvaluateContactRequest
                {
                    SegmentId = journey.TriggerDefinition.SegmentId.ToString(),
                    ContactId = contactId.ToString(),
                    TenantId = tenantId.ToString()
                },
                deadline: DateTime.UtcNow.AddSeconds(30),
                cancellationToken: cancellationToken);

            if (!evaluation.Matches)
            {
                continue;
            }

            var instance = buildInstance(journey);
            await dbContext.JourneyInstances.AddAsync(instance, cancellationToken);

            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (IsDuplicateInstanceConstraint(ex))
            {
                dbContext.Entry(instance).State = EntityState.Detached;
                logger.LogInformation(
                    "Journey instance already exists. JourneyId={JourneyId}, ContactId={ContactId}, TenantId={TenantId}",
                    journey.Id,
                    contactId,
                    tenantId);
            }
        }
    }

    private static bool IsDuplicateInstanceConstraint(DbUpdateException exception)
    {
        if (exception.InnerException is SqlException sqlException)
        {
            return sqlException.Number is 2601 or 2627;
        }

        var innerMessage = exception.InnerException?.Message ?? string.Empty;
        return innerMessage.Contains("IX_JourneyInstances_JourneyId_ContactId", StringComparison.OrdinalIgnoreCase)
            || innerMessage.Contains("duplicate", StringComparison.OrdinalIgnoreCase)
            || innerMessage.Contains("unique", StringComparison.OrdinalIgnoreCase);
    }
}
