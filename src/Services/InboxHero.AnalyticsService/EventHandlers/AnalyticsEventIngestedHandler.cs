namespace InboxHero.AnalyticsService.EventHandlers;

public sealed class AnalyticsEventIngestedHandler(
    AnalyticsDbContext dbContext,
    ILogger<AnalyticsEventIngestedHandler> logger)
    : IRequestHandler<AnalyticsEventIngested>
{
    public async Task Handle(AnalyticsEventIngested request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(request.Id))
        {
            logger.LogWarning("Received AnalyticsEventIngested with null or empty Id — skipping.");
            return;
        }

        await dbContext.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO \"AnalyticsEvents\"
                (\"Id\", \"EventType\", \"CampaignId\", \"ContactId\", \"TenantId\", \"Timestamp\", \"LinkId\", \"Url\", \"UserAgent\", \"IpHash\")
            VALUES
                ({request.Id}, {request.EventType.ToString()}, {request.CampaignId}, {request.ContactId}, {request.TenantId}, {request.Timestamp}, {request.LinkId}, {request.Url}, {request.UserAgent}, {request.IpHash})
            ON CONFLICT (\"Id\") DO NOTHING
            """, cancellationToken);

        logger.LogDebug(
            "Ingested analytics event. Id={Id} EventType={EventType} CampaignId={CampaignId}",
            request.Id, request.EventType, request.CampaignId);
    }
}
