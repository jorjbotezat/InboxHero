namespace InboxHero.JourneyService.Features.Journeys.GetMetrics;

public sealed record GetJourneyMetricsQuery(Guid TenantId, Guid JourneyId) : IRequest<JourneyMetricsSnapshot>;

public sealed class GetJourneyMetricsQueryHandler(
    JourneyDbContext dbContext,
    IJourneyMetricsSnapshotBuilder metricsBuilder) : IRequestHandler<GetJourneyMetricsQuery, JourneyMetricsSnapshot>
{
    public async Task<JourneyMetricsSnapshot> Handle(
        GetJourneyMetricsQuery request,
        CancellationToken cancellationToken)
    {
        var exists = await dbContext.Journeys
            .AsNoTracking()
            .AnyAsync(j => j.TenantId == request.TenantId && j.Id == request.JourneyId, cancellationToken);

        if (!exists)
        {
            throw new NotFoundException($"Journey with ID {request.JourneyId} not found.");
        }

        return await metricsBuilder.BuildAsync(request.TenantId, request.JourneyId, cancellationToken);
    }
}
