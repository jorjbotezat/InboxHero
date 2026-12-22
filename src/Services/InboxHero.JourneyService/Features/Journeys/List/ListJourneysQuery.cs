namespace InboxHero.JourneyService.Features.Journeys.List;

public sealed record ListJourneysQuery(
    Guid TenantId,
    int Page,
    int PageSize,
    JourneyStatus? Status) : IRequest<PaginatedResult<JourneyListItem>>;

public sealed class ListJourneysQueryHandler(JourneyDbContext dbContext)
    : IRequestHandler<ListJourneysQuery, PaginatedResult<JourneyListItem>>
{
    public async Task<PaginatedResult<JourneyListItem>> Handle(
        ListJourneysQuery request,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Journeys
            .AsNoTracking()
            .Where(j => j.TenantId == request.TenantId);

        if (request.Status.HasValue)
        {
            query = query.Where(j => j.Status == request.Status.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var journeys = await query
            .OrderByDescending(j => j.CreatedAt)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToListAsync(cancellationToken);

        var journeyIds = journeys.Select(j => j.Id).ToList();
        var stats = await dbContext.JourneyEnrollments
            .AsNoTracking()
            .Where(e => e.TenantId == request.TenantId && journeyIds.Contains(e.JourneyId))
            .GroupBy(e => new { e.JourneyId, e.Status })
            .Select(g => new EnrollmentStatusCount(g.Key.JourneyId, g.Key.Status, g.Count()))
            .ToListAsync(cancellationToken);

        var items = journeys.Select(j => MapToListItem(j, stats)).ToList();
        return new PaginatedResult<JourneyListItem>(items, request.Page, request.PageSize, totalCount);
    }

    private static JourneyListItem MapToListItem(Journey journey, List<EnrollmentStatusCount> allStats)
    {
        var graph = JsonSerializer.Deserialize(
            journey.DraftDefinitionJson,
            JourneyServiceJsonContext.Default.JourneyGraphDefinition);
        var stats = allStats.Where(s => s.JourneyId == journey.Id).ToList();
        var total = stats.Sum(s => s.Count);
        var active = stats
            .Where(s => s.Status is JourneyEnrollmentStatus.Active
                or JourneyEnrollmentStatus.AwaitingEmailDispatch
                or JourneyEnrollmentStatus.Waiting
                or JourneyEnrollmentStatus.Processing)
            .Sum(s => s.Count);
        var completed = stats.Where(s => s.Status == JourneyEnrollmentStatus.Completed).Sum(s => s.Count);

        return new JourneyListItem(
            journey.Id,
            journey.Name,
            journey.Description,
            journey.Status,
            journey.ReEnrollmentPolicy,
            journey.ActiveVersionNumber,
            graph?.FindTriggerNode()?.TriggerType,
            total,
            active,
            completed,
            journey.PublishedAt,
            journey.CreatedAt,
            journey.LastModifiedAt);
    }

    private sealed record EnrollmentStatusCount(Guid JourneyId, JourneyEnrollmentStatus Status, int Count);
}
