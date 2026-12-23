namespace InboxHero.JourneyService.Features.Journeys.Pause;

public sealed record PauseJourneyCommand(Guid TenantId, Guid Id) : IRequest<Journey>;

public sealed class PauseJourneyCommandHandler(JourneyDbContext dbContext)
    : IRequestHandler<PauseJourneyCommand, Journey>
{
    public async Task<Journey> Handle(PauseJourneyCommand request, CancellationToken cancellationToken)
    {
        var journey = await dbContext.Journeys
            .FirstOrDefaultAsync(j => j.TenantId == request.TenantId && j.Id == request.Id, cancellationToken)
            ?? throw new NotFoundException($"Journey with ID {request.Id} not found.");

        journey.Pause();
        await dbContext.SaveChangesAsync(cancellationToken);
        return journey;
    }
}
