namespace InboxHero.JourneyService.Features.Journeys.ExitEnrollment;

public sealed record ExitJourneyEnrollmentCommand(Guid TenantId, Guid JourneyId, Guid EnrollmentId) : IRequest;

public sealed class ExitJourneyEnrollmentCommandHandler(
    JourneyDbContext dbContext,
    IJourneyMetricsSnapshotBuilder metricsBuilder,
    IJourneyMetricsBroadcaster metricsBroadcaster) : IRequestHandler<ExitJourneyEnrollmentCommand>
{
    public async Task Handle(ExitJourneyEnrollmentCommand request, CancellationToken cancellationToken)
    {
        var enrollment = await dbContext.JourneyEnrollments
            .FirstOrDefaultAsync(
                e => e.TenantId == request.TenantId && e.JourneyId == request.JourneyId && e.Id == request.EnrollmentId,
                cancellationToken)
            ?? throw new NotFoundException($"Enrollment {request.EnrollmentId} not found.");

        if (enrollment.IsTerminal)
        {
            return;
        }

        enrollment.Exit(JourneyExitReason.ManualExit, DateTime.UtcNow);
        await dbContext.SaveChangesAsync(cancellationToken);

        var snapshot = await metricsBuilder.BuildAsync(request.TenantId, request.JourneyId, cancellationToken);
        metricsBroadcaster.Publish(request.TenantId, request.JourneyId, snapshot);
    }
}
