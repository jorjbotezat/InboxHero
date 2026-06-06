namespace InboxHero.CampaignService.Features.Journeys.Get;

public sealed record GetJourneyQuery(Guid JourneyId, Guid TenantId) : IRequest<AutomationJourney>;

public sealed class GetJourneyQueryHandler(
    CampaignDbContext dbContext,
    ILogger<GetJourneyQueryHandler> logger) : IRequestHandler<GetJourneyQuery, AutomationJourney>
{
    public async Task<AutomationJourney> Handle(GetJourneyQuery request, CancellationToken cancellationToken)
    {
        var journey = await dbContext.AutomationJourneys
            .AsNoTracking()
            .FirstOrDefaultAsync(j => j.Id == request.JourneyId && j.TenantId == request.TenantId, cancellationToken);

        if (journey is null)
        {
            logger.LogWarning("Journey not found. JourneyId={JourneyId}", request.JourneyId);
            throw new NotFoundException($"Journey with ID {request.JourneyId} not found.");
        }

        return journey;
    }
}
