namespace InboxHero.AnalyticsService.Features.Recipients.GetCampaignRecipients;

public sealed record GetCampaignRecipientsQuery(
    Guid CampaignId,
    Guid TenantId,
    int Page = 1,
    int PageSize = 10,
    string? Filter = null) : IRequest<PaginatedResult<CampaignRecipientEngagementResponse>>;

public sealed class GetCampaignRecipientsQueryHandler(
    AnalyticsDbContext db) : IRequestHandler<GetCampaignRecipientsQuery, PaginatedResult<CampaignRecipientEngagementResponse>>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task<PaginatedResult<CampaignRecipientEngagementResponse>> Handle(
        GetCampaignRecipientsQuery request,
        CancellationToken cancellationToken)
    {
        var page = request.Page < 1 ? 1 : request.Page;
        var pageSize = request.PageSize < 1 ? 10 : Math.Min(request.PageSize, 100);
        var normalizedFilter = request.Filter?.Trim().ToLowerInvariant();

        var recipientsQuery = db.CampaignRecipients
            .AsNoTracking()
            .Where(r => r.CampaignId == request.CampaignId && r.TenantId == request.TenantId);

        if (!string.IsNullOrEmpty(normalizedFilter) && normalizedFilter != "all")
        {
            var eventType = normalizedFilter switch
            {
                "sent" or "reached" => (AnalyticsEventType?)AnalyticsEventType.EmailSent,
                "opened" => AnalyticsEventType.EmailOpened,
                "clicked" => AnalyticsEventType.LinkClicked,
                "failed" => AnalyticsEventType.EmailFailed,
                _ => null
            };

            if (eventType.HasValue)
            {
                var targetEventType = eventType.Value;
                var matchingContactIds = db.AnalyticsEvents
                    .AsNoTracking()
                    .Where(e =>
                        e.CampaignId == request.CampaignId &&
                        e.TenantId == request.TenantId &&
                        e.EventType == targetEventType)
                    .Select(e => e.ContactId)
                    .Distinct();

                recipientsQuery = recipientsQuery.Where(r => matchingContactIds.Contains(r.ContactId));
            }
        }

        var totalCount = await recipientsQuery.LongCountAsync(cancellationToken);
        if (totalCount == 0)
        {
            return PaginatedResult<CampaignRecipientEngagementResponse>.Empty(page, pageSize);
        }

        var pageRecipients = await recipientsQuery
            .OrderBy(r => r.CreatedAt)
            .ThenBy(r => r.ContactId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var pageContactIds = pageRecipients.Select(r => r.ContactId).ToList();

        var pageEvents = await db.AnalyticsEvents
            .AsNoTracking()
            .Where(e =>
                e.CampaignId == request.CampaignId &&
                e.TenantId == request.TenantId &&
                pageContactIds.Contains(e.ContactId))
            .ToListAsync(cancellationToken);

        var eventsByContact = pageEvents
            .GroupBy(e => e.ContactId)
            .ToDictionary(g => g.Key, g => g.ToList());

        List<CampaignRecipientEngagementResponse> items = [with(capacity: pageRecipients.Count)];

        foreach (var recipient in pageRecipients)
        {
            ContactSearchDocument? contact = null;
            if (!string.IsNullOrWhiteSpace(recipient.ContactContent))
            {
                try
                {
                    contact = JsonSerializer.Deserialize<ContactSearchDocument>(recipient.ContactContent, JsonOptions);
                }
                catch (JsonException)
                {
                    contact = null;
                }
            }

            eventsByContact.TryGetValue(recipient.ContactId, out var contactEvents);
            contactEvents ??= [];

            var sentEvent = contactEvents
                .Where(e => e.EventType == AnalyticsEventType.EmailSent)
                .OrderByDescending(e => e.Timestamp)
                .FirstOrDefault();

            var failedEvent = contactEvents
                .Where(e => e.EventType == AnalyticsEventType.EmailFailed)
                .OrderByDescending(e => e.Timestamp)
                .FirstOrDefault();

            var openEvents = contactEvents
                .Where(e => e.EventType == AnalyticsEventType.EmailOpened)
                .OrderBy(e => e.Timestamp)
                .ToList();

            var clickEvents = contactEvents
                .Where(e => e.EventType == AnalyticsEventType.LinkClicked)
                .OrderBy(e => e.Timestamp)
                .ToList();

            var deliveryStatus = "Pending";
            if (sentEvent is not null)
            {
                deliveryStatus = "Sent";
            }
            else if (failedEvent is not null)
            {
                deliveryStatus = "Failed";
            }

            var sentAt = sentEvent?.Timestamp ?? failedEvent?.Timestamp;
            var firstOpenedAt = openEvents.Count > 0 ? openEvents[0].Timestamp : (DateTimeOffset?)null;
            var lastOpenedAt = openEvents.Count > 0 ? openEvents[^1].Timestamp : (DateTimeOffset?)null;
            var lastClickedAt = clickEvents.Count > 0 ? clickEvents[^1].Timestamp : (DateTimeOffset?)null;
            var clickedUrls = clickEvents
                .Where(e => !string.IsNullOrWhiteSpace(e.Url))
                .Select(e => e.Url!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            items.Add(new CampaignRecipientEngagementResponse(
                ContactId: recipient.ContactId,
                Email: contact?.Email ?? string.Empty,
                FirstName: contact?.FirstName,
                LastName: contact?.LastName,
                Company: contact?.Company,
                DeliveryStatus: deliveryStatus,
                SentAt: sentAt,
                OpenCount: openEvents.Count,
                FirstOpenedAt: firstOpenedAt,
                LastOpenedAt: lastOpenedAt,
                ClickCount: clickEvents.Count,
                LastClickedAt: lastClickedAt,
                ClickedUrls: clickedUrls));
        }

        return PaginatedResult<CampaignRecipientEngagementResponse>.Create(items, page, pageSize, totalCount);
    }
}
