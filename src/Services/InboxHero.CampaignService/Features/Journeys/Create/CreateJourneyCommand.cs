namespace InboxHero.CampaignService.Features.Journeys.Create;

public sealed record CreateJourneyCommand(
    Guid TenantId,
    string Name,
    Guid SegmentId,
    Guid TemplateId,
    string FromName,
    string FromEmail,
    string Subject) : IRequest<AutomationJourney>;

public sealed class CreateJourneyCommandHandler(
    CampaignDbContext dbContext,
    ILogger<CreateJourneyCommandHandler> logger) : IRequestHandler<CreateJourneyCommand, AutomationJourney>
{
    public async Task<AutomationJourney> Handle(CreateJourneyCommand request, CancellationToken cancellationToken)
    {
        var journey = new AutomationJourney(
            tenantId: request.TenantId,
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

        await dbContext.AutomationJourneys.AddAsync(journey, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Journey created. JourneyId={JourneyId}, TenantId={TenantId}", journey.Id, request.TenantId);
        return journey;
    }
}
