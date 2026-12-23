namespace InboxHero.AnalyticsService.EventHandlers;

public sealed class EmailFailedEventHandler(
    AnalyticsDbContext dbContext,
    ILogger<EmailFailedEventHandler> logger)
    : IRequestHandler<EmailFailedEvent>
{
    public static string BuildEventId(EmailFailedEvent request) =>
        request.JourneyEnrollmentId is Guid enrollmentId
            ? $"{request.CampaignId}-{request.ContactId}-{enrollmentId:N}-EmailFailed"
            : $"{request.CampaignId}-{request.ContactId}-EmailFailed";

    public async Task Handle(EmailFailedEvent request, CancellationToken cancellationToken)
    {
        var id = BuildEventId(request);
        var timestamp = new DateTimeOffset(request.FailedAt, TimeSpan.Zero);

        await dbContext.Database.ExecuteSqlAsync($"""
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
