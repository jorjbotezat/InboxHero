namespace InboxHero.JourneyService.Features.Journeys.Stop;

public sealed record StopJourneyCommand(Guid TenantId, Guid Id) : IRequest<Journey>;

public sealed class StopJourneyCommandHandler(
    JourneyDbContext dbContext,
    ILogger<StopJourneyCommandHandler> logger) : IRequestHandler<StopJourneyCommand, Journey>
{
    public async Task<Journey> Handle(StopJourneyCommand request, CancellationToken cancellationToken)
    {
        var journey = await dbContext.Journeys
            .FirstOrDefaultAsync(j => j.TenantId == request.TenantId && j.Id == request.Id, cancellationToken)
            ?? throw new NotFoundException($"Journey with ID {request.Id} not found.");

        journey.Stop();

        var activeEnrollments = await dbContext.JourneyEnrollments
            .Where(e =>
                e.TenantId == request.TenantId &&
                e.JourneyId == request.Id &&
                (e.Status == JourneyEnrollmentStatus.Active ||
                 e.Status == JourneyEnrollmentStatus.AwaitingEmailDispatch ||
                 e.Status == JourneyEnrollmentStatus.Waiting ||
                 e.Status == JourneyEnrollmentStatus.Processing))
            .ToListAsync(cancellationToken);

        var now = DateTime.UtcNow;
        foreach (var enrollment in activeEnrollments)
        {
            enrollment.Exit(JourneyExitReason.JourneyStopped, now);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Stopped Journey {JourneyId} and exited {Count} active enrollment(s)",
            journey.Id, activeEnrollments.Count);

        return journey;
    }
}
