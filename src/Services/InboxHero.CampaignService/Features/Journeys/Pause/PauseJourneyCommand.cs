namespace InboxHero.CampaignService.Features.Journeys.Pause;

public sealed record PauseJourneyCommand(Guid JourneyId, Guid TenantId) : IRequest<AutomationJourney>;

public sealed class PauseJourneyCommandHandler(
    CampaignDbContext dbContext,
    ILogger<PauseJourneyCommandHandler> logger) : IRequestHandler<PauseJourneyCommand, AutomationJourney>
{
    public async Task<AutomationJourney> Handle(PauseJourneyCommand request, CancellationToken cancellationToken)
    {
        var journey = await dbContext.AutomationJourneys
            .FirstOrDefaultAsync(j => j.Id == request.JourneyId && j.TenantId == request.TenantId, cancellationToken);

        if (journey is null)
        {
            logger.LogWarning("Journey not found. JourneyId={JourneyId}", request.JourneyId);
            throw new NotFoundException($"Journey with ID {request.JourneyId} not found.");
        }

        journey.Pause();
        await dbContext.SaveChangesAsync(cancellationToken);
        return journey;
    }
}
