namespace InboxHero.AnalyticsService.EventHandlers;

public sealed class EmailSentEventHandler(
    AnalyticsDbContext dbContext,
    ILogger<EmailSentEventHandler> logger)
    : IRequestHandler<EmailSentEvent>
{
    public static string BuildEventId(EmailSentEvent request) =>
        request.JourneyEnrollmentId is Guid enrollmentId
            ? $"{request.CampaignId}-{request.ContactId}-{enrollmentId:N}-EmailSent"
            : $"{request.CampaignId}-{request.ContactId}-EmailSent";

    public async Task Handle(EmailSentEvent request, CancellationToken cancellationToken)
    {
        var id = BuildEventId(request);
        var timestamp = new DateTimeOffset(request.SentAt, TimeSpan.Zero);

        if (dbContext.Database.IsRelational())
        {
            await InsertRelationalAsync(request, id, timestamp, cancellationToken);
        }
        else
        {
            await InsertInMemoryAsync(request, id, timestamp, cancellationToken);
        }

        logger.LogDebug(
            "Recorded EmailSent. CampaignId={CampaignId} ContactId={ContactId} JourneyEnrollmentId={JourneyEnrollmentId}",
            request.CampaignId, request.ContactId, request.JourneyEnrollmentId);
    }

    private async Task InsertRelationalAsync(
        EmailSentEvent request,
        string id,
        DateTimeOffset timestamp,
        CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlAsync($"""
            INSERT INTO "AnalyticsEvents"
                ("Id", "EventType", "CampaignId", "ContactId", "TenantId", "Timestamp", "LinkId", "Url", "UserAgent", "IpHash")
            VALUES
                ({id}, {"EmailSent"}, {request.CampaignId}, {request.ContactId}, {request.TenantId}, {timestamp}, {(Guid?)null}, {(string?)null}, {(string?)null}, {(string?)null})
            ON CONFLICT ("Id") DO NOTHING
            """, cancellationToken);

        if (request.JourneyEnrollmentId.HasValue)
        {
            await dbContext.Database.ExecuteSqlAsync($"""
                INSERT INTO "CampaignRecipients"
                    ("Id", "CampaignId", "TenantId", "ContactId", "ContactContent", "CreatedAt")
                VALUES
                    ({Guid.CreateVersion7()}, {request.CampaignId}, {request.TenantId}, {request.ContactId}, {"{}"}, {timestamp})
                ON CONFLICT ("CampaignId", "ContactId") DO NOTHING
                """, cancellationToken);
        }
    }

    private async Task InsertInMemoryAsync(
        EmailSentEvent request,
        string id,
        DateTimeOffset timestamp,
        CancellationToken cancellationToken)
    {
        if (!await dbContext.AnalyticsEvents.AnyAsync(e => e.Id == id, cancellationToken))
        {
            dbContext.AnalyticsEvents.Add(new AnalyticsEvent
            {
                Id = id,
                EventType = AnalyticsEventType.EmailSent,
                CampaignId = request.CampaignId,
                ContactId = request.ContactId,
                TenantId = request.TenantId,
                Timestamp = timestamp
            });
        }

        if (request.JourneyEnrollmentId.HasValue &&
            !await dbContext.CampaignRecipients.AnyAsync(
                r => r.CampaignId == request.CampaignId && r.ContactId == request.ContactId,
                cancellationToken))
        {
            dbContext.CampaignRecipients.Add(new CampaignRecipient
            {
                Id = Guid.CreateVersion7(),
                CampaignId = request.CampaignId,
                TenantId = request.TenantId,
                ContactId = request.ContactId,
                ContactContent = "{}",
                CreatedAt = timestamp
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
