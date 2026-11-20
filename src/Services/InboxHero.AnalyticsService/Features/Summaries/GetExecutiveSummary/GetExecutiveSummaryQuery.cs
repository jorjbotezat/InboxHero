using InboxHero.AnalyticsService.Infrastructure.AI;

namespace InboxHero.AnalyticsService.Features.Summaries.GetExecutiveSummary;

public sealed record GetExecutiveSummaryQuery(
    Guid CampaignId,
    Guid TenantId) : IRequest<CampaignExecutiveSummaryResponse?>;

public sealed class GetExecutiveSummaryQueryHandler(
    AnalyticsDbContext db,
    ICampaignMetricsSnapshotReader metricsReader) : IRequestHandler<GetExecutiveSummaryQuery, CampaignExecutiveSummaryResponse?>
{
    public async Task<CampaignExecutiveSummaryResponse?> Handle(
        GetExecutiveSummaryQuery request,
        CancellationToken cancellationToken)
    {
        var existing = await db.CampaignExecutiveSummaries
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.TenantId == request.TenantId && x.CampaignId == request.CampaignId,
                cancellationToken);

        if (existing is not null)
        {
            if (existing.Status is ExecutiveSummaryStatus.Failed or ExecutiveSummaryStatus.Unavailable)
            {
                var refreshedMetrics = await metricsReader.ReadAsync(request.TenantId, request.CampaignId, cancellationToken);
                return ExecutiveSummaryMapper.ToResponse(existing, refreshedMetrics?.Metrics);
            }

            return ExecutiveSummaryMapper.ToResponse(existing);
        }

        var metricsInput = await metricsReader.ReadAsync(request.TenantId, request.CampaignId, cancellationToken);
        if (metricsInput is null)
        {
            return null;
        }

        return ExecutiveSummaryMapper.CreateNotGenerated(
            request.CampaignId,
            request.TenantId,
            metricsInput.Metrics);
    }
}
