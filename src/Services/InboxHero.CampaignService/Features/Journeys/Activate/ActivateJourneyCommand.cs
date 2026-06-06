namespace InboxHero.CampaignService.Features.Journeys.Activate;

public sealed record ActivateJourneyCommand(Guid JourneyId, Guid TenantId) : IRequest<AutomationJourney>;

public sealed class ActivateJourneyCommandHandler(
    CampaignDbContext dbContext,
    ILogger<ActivateJourneyCommandHandler> logger) : IRequestHandler<ActivateJourneyCommand, AutomationJourney>
{
    public async Task<AutomationJourney> Handle(ActivateJourneyCommand request, CancellationToken cancellationToken)
    {
        var journey = await dbContext.AutomationJourneys
            .FirstOrDefaultAsync(j => j.Id == request.JourneyId && j.TenantId == request.TenantId, cancellationToken);

        if (journey is null)
        {
            logger.LogWarning("Journey not found. JourneyId={JourneyId}", request.JourneyId);
            throw new NotFoundException($"Journey with ID {request.JourneyId} not found.");
        }

        journey.Activate();
        await dbContext.SaveChangesAsync(cancellationToken);
        return journey;
    }
}
