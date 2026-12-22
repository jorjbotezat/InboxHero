namespace InboxHero.JourneyService.Features.Journeys.ListEnrollments;

public sealed record ListJourneyEnrollmentsQuery(
    Guid TenantId,
    Guid JourneyId,
    int Page,
    int PageSize,
    JourneyEnrollmentStatus? Status,
    string? NodeId) : IRequest<PaginatedResult<JourneyEnrollmentItem>>;

public sealed class ListJourneyEnrollmentsQueryHandler(JourneyDbContext dbContext)
    : IRequestHandler<ListJourneyEnrollmentsQuery, PaginatedResult<JourneyEnrollmentItem>>
{
    public async Task<PaginatedResult<JourneyEnrollmentItem>> Handle(
        ListJourneyEnrollmentsQuery request,
        CancellationToken cancellationToken)
    {
        var query = dbContext.JourneyEnrollments
            .AsNoTracking()
            .Where(e => e.TenantId == request.TenantId && e.JourneyId == request.JourneyId);

        if (request.Status.HasValue)
        {
            query = query.Where(e => e.Status == request.Status.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.NodeId))
        {
            query = query.Where(e => e.CurrentNodeId == request.NodeId);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var enrollments = await query
            .OrderByDescending(e => e.EnrolledAtUtc)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToListAsync(cancellationToken);

        var enrollmentIds = enrollments.Select(e => e.Id).ToList();
        var stepsByEnrollment = (await dbContext.JourneyStepExecutions
            .AsNoTracking()
            .Where(s => enrollmentIds.Contains(s.EnrollmentId))
            .OrderBy(s => s.OccurredAtUtc)
            .ToListAsync(cancellationToken))
            .GroupBy(s => s.EnrollmentId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<JourneyStepTimelineItem>)[.. g.Select(s =>
                    new JourneyStepTimelineItem(s.NodeId, s.NodeType, s.Outcome, s.OccurredAtUtc))]);

        var items = enrollments.Select(e => new JourneyEnrollmentItem(
            e.Id,
            e.ContactId,
            e.VersionNumber,
            e.EnrollmentNumber,
            e.CurrentNodeId,
            e.Status,
            e.NextWakeAtUtc,
            e.EnrolledAtUtc,
            e.CompletedAtUtc,
            e.ExitReason,
            e.LastError,
            stepsByEnrollment.GetValueOrDefault(e.Id) ?? [])).ToList();

        return new PaginatedResult<JourneyEnrollmentItem>(items, request.Page, request.PageSize, totalCount);
    }
}
