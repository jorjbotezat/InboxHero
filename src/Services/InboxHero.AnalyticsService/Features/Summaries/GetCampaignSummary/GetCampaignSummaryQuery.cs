namespace InboxHero.AnalyticsService.Features.Summaries.GetCampaignSummary;

public sealed record GetCampaignSummaryQuery(
    Guid CampaignId,
    Guid TenantId,
    bool BypassMaterializedView = false) : IRequest<CampaignSummaryResponse?>;

public sealed class GetCampaignSummaryQueryHandler(
    AnalyticsDbContext db,
    ILogger<GetCampaignSummaryQueryHandler> logger) : IRequestHandler<GetCampaignSummaryQuery, CampaignSummaryResponse?>
{
    public async Task<CampaignSummaryResponse?> Handle(GetCampaignSummaryQuery request, CancellationToken cancellationToken)
    {
        if (db.Database.IsRelational() && !request.BypassMaterializedView)
        {
            var result = await db.Database
                .SqlQuery<CampaignSummaryResponse>($"""
                    SELECT "CampaignId", "TenantId", "EmailsSent", "EmailsOpened",
                           "UniqueOpens", "TotalClicks", "UniqueClicks"
                    FROM "mv_campaign_summaries"
                    WHERE "CampaignId" = {request.CampaignId}
                      AND "TenantId"   = {request.TenantId}
                    """)
                .FirstOrDefaultAsync(cancellationToken);

            if (result is not null)
            {
                return result;
            }
        }

        logger.LogDebug(
            "Fetching live campaign summary from AnalyticsEvents. CampaignId={CampaignId}, BypassMv={BypassMv}",
            request.CampaignId, request.BypassMaterializedView);

        var baseEvents = db.AnalyticsEvents
            .AsNoTracking()
            .Where(e => e.CampaignId == request.CampaignId && e.TenantId == request.TenantId);

        var emailsSent = await baseEvents
            .LongCountAsync(e => e.EventType == AnalyticsEventType.EmailSent, cancellationToken);
        var emailsOpened = await baseEvents
            .LongCountAsync(e => e.EventType == AnalyticsEventType.EmailOpened, cancellationToken);
        var uniqueOpens = await baseEvents
            .Where(e => e.EventType == AnalyticsEventType.EmailOpened)
            .Select(e => e.ContactId)
            .Distinct()
            .LongCountAsync(cancellationToken);
        var totalClicks = await baseEvents
            .LongCountAsync(e => e.EventType == AnalyticsEventType.LinkClicked, cancellationToken);
        var uniqueClicks = await baseEvents
            .Where(e => e.EventType == AnalyticsEventType.LinkClicked)
            .Select(e => e.ContactId)
            .Distinct()
            .LongCountAsync(cancellationToken);

        return new CampaignSummaryResponse(
            request.CampaignId,
            request.TenantId,
            emailsSent,
            emailsOpened,
            uniqueOpens,
            totalClicks,
            uniqueClicks);
    }
}
