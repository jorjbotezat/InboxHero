namespace InboxHero.CampaignService.Features.Journeys.Update;

public sealed record UpdateJourneyCommand(
    Guid JourneyId,
    Guid TenantId,
    string Name,
    Guid SegmentId,
    Guid TemplateId,
    string FromName,
    string FromEmail,
    string Subject) : IRequest<AutomationJourney>;

public sealed class UpdateJourneyCommandHandler(
    CampaignDbContext dbContext,
    ILogger<UpdateJourneyCommandHandler> logger) : IRequestHandler<UpdateJourneyCommand, AutomationJourney>
{
    public async Task<AutomationJourney> Handle(UpdateJourneyCommand request, CancellationToken cancellationToken)
    {
        var journey = await dbContext.AutomationJourneys
            .FirstOrDefaultAsync(j => j.Id == request.JourneyId && j.TenantId == request.TenantId, cancellationToken);

        if (journey is null)
        {
            logger.LogWarning("Journey not found. JourneyId={JourneyId}", request.JourneyId);
            throw new NotFoundException($"Journey with ID {request.JourneyId} not found.");
        }

        journey.Update(
            name: request.Name,
            triggerDefinition: new TriggerDefinition(TriggerType.SegmentCriteria, request.SegmentId),
            actions:
            [
                new JourneyAction(
                    stepOrder: 1,
                    type: ActionType.SendEmail,
                    templateId: request.TemplateId,
                    fromName: request.FromName,
                    fromEmail: request.FromEmail,
                    subject: request.Subject)
            ]);

        await dbContext.SaveChangesAsync(cancellationToken);
        return journey;
    }
}
