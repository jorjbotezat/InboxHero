namespace InboxHero.CampaignService.Features.Journeys.List;

public sealed record ListJourneysQuery(
    Guid TenantId,
    int Page,
    int PageSize,
    JourneyStatus? Status) : IRequest<PaginatedResult<AutomationJourney>>;

public sealed class ListJourneysQueryHandler(CampaignDbContext dbContext)
    : IRequestHandler<ListJourneysQuery, PaginatedResult<AutomationJourney>>
{
    public async Task<PaginatedResult<AutomationJourney>> Handle(ListJourneysQuery request, CancellationToken cancellationToken)
    {
        var query = dbContext.AutomationJourneys
            .AsNoTracking()
            .Where(j => j.TenantId == request.TenantId);

        if (request.Status.HasValue)
        {
            query = query.Where(j => j.Status == request.Status.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(j => j.CreatedAt)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToListAsync(cancellationToken);

        return new PaginatedResult<AutomationJourney>(items, request.Page, request.PageSize, totalCount);
    }
}
