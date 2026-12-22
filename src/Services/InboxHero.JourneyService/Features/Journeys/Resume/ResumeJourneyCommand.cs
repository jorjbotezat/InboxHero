namespace InboxHero.JourneyService.Features.Journeys.Resume;

public sealed record ResumeJourneyCommand(Guid TenantId, Guid Id) : IRequest<Journey>;

public sealed class ResumeJourneyCommandHandler(JourneyDbContext dbContext)
    : IRequestHandler<ResumeJourneyCommand, Journey>
{
    public async Task<Journey> Handle(ResumeJourneyCommand request, CancellationToken cancellationToken)
    {
        var journey = await dbContext.Journeys
            .FirstOrDefaultAsync(j => j.TenantId == request.TenantId && j.Id == request.Id, cancellationToken)
            ?? throw new NotFoundException($"Journey with ID {request.Id} not found.");

        journey.Resume();
        await dbContext.SaveChangesAsync(cancellationToken);
        return journey;
    }
}
