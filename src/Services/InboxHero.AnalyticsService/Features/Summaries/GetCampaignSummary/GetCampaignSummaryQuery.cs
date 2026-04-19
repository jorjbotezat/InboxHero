namespace InboxHero.AnalyticsService.Features.Summaries.GetCampaignSummary;

public sealed record GetCampaignSummaryQuery(Guid CampaignId, Guid TenantId) : IRequest<CampaignSummaryDto?>;

public sealed class GetCampaignSummaryQueryHandler(
    AnalyticsDbContext db,
    ILogger<GetCampaignSummaryQueryHandler> logger) : IRequestHandler<GetCampaignSummaryQuery, CampaignSummaryDto?>
{
    public async Task<CampaignSummaryDto?> Handle(GetCampaignSummaryQuery request, CancellationToken cancellationToken)
    {
        var result = await db.Database
            .SqlQuery<CampaignSummaryDto>($"""
                SELECT "CampaignId", "TenantId", "EmailsSent", "EmailsOpened",
                       "UniqueOpens", "TotalClicks", "UniqueClicks"
                FROM "mv_campaign_summaries"
                WHERE "CampaignId" = {request.CampaignId}
                  AND "TenantId"   = {request.TenantId}
                """)
            .FirstOrDefaultAsync(cancellationToken);

        if (result is null)
        {
            logger.LogWarning("Campaign summary not found. CampaignId={CampaignId}", request.CampaignId);
        }

        return result;
    }
}
