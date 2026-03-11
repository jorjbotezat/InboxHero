using InboxHero.AnalyticsService.Events;

namespace InboxHero.AnalyticsService.EventHandlers;

public sealed class EmailSentEventHandler(
    AnalyticsDbContext dbContext,
    ILogger<EmailSentEventHandler> logger)
    : IRequestHandler<EmailSentEvent>
{
    public async Task Handle(EmailSentEvent request, CancellationToken cancellationToken)
    {
        // One send per contact per campaign — deterministic ID for idempotency
        var id = $"{request.CampaignId}-{request.ContactId}-EmailSent";
        var timestamp = new DateTimeOffset(request.SentAt, TimeSpan.Zero);

        await dbContext.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "AnalyticsEvents"
                ("Id", "EventType", "CampaignId", "ContactId", "TenantId", "Timestamp", "LinkId", "Url", "UserAgent", "IpHash")
            VALUES
                ({id}, {"EmailSent"}, {request.CampaignId}, {request.ContactId}, {request.TenantId}, {timestamp}, {(Guid?)null}, {(string?)null}, {(string?)null}, {(string?)null})
            ON CONFLICT ("Id") DO NOTHING
            """, cancellationToken);

        logger.LogDebug(
            "Recorded EmailSent. CampaignId={CampaignId} ContactId={ContactId}",
            request.CampaignId, request.ContactId);
    }
}
