using InboxHero.AnalyticsService.Events;

namespace InboxHero.AnalyticsService.EventHandlers;

public sealed class EmailFailedEventHandler(
    AnalyticsDbContext dbContext,
    ILogger<EmailFailedEventHandler> logger)
    : IRequestHandler<EmailFailedEvent>
{
    public async Task Handle(EmailFailedEvent request, CancellationToken cancellationToken)
    {
        // One failure per contact per campaign — deterministic ID for idempotency
        var id = $"{request.CampaignId}-{request.ContactId}-EmailFailed";
        var timestamp = new DateTimeOffset(request.FailedAt, TimeSpan.Zero);

        await dbContext.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "AnalyticsEvents"
                ("Id", "EventType", "CampaignId", "ContactId", "TenantId", "Timestamp", "LinkId", "Url", "UserAgent", "IpHash")
            VALUES
                ({id}, {"EmailFailed"}, {request.CampaignId}, {request.ContactId}, {request.TenantId}, {timestamp}, {(Guid?)null}, {(string?)null}, {(string?)null}, {(string?)null})
            ON CONFLICT ("Id") DO NOTHING
            """, cancellationToken);

        logger.LogDebug(
            "Recorded EmailFailed. CampaignId={CampaignId} ContactId={ContactId} Reason={Reason}",
            request.CampaignId, request.ContactId, request.Reason);
    }
}
