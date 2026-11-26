namespace InboxHero.AnalyticsService.Features.Contacts.GetContactCampaigns;

public sealed record GetContactCampaignsQuery(
    Guid ContactId,
    Guid TenantId) : IRequest<IReadOnlyList<ContactCampaignEngagementResponse>>;

public sealed class GetContactCampaignsQueryHandler(
    AnalyticsDbContext db) : IRequestHandler<GetContactCampaignsQuery, IReadOnlyList<ContactCampaignEngagementResponse>>
{
    public async Task<IReadOnlyList<ContactCampaignEngagementResponse>> Handle(
        GetContactCampaignsQuery request,
        CancellationToken cancellationToken)
    {
        var recipientEntries = await db.CampaignRecipients
            .AsNoTracking()
            .Where(r => r.ContactId == request.ContactId && r.TenantId == request.TenantId)
            .Select(r => new { r.CampaignId, r.CreatedAt })
            .ToListAsync(cancellationToken);

        var contactEvents = await db.AnalyticsEvents
            .AsNoTracking()
            .Where(e => e.ContactId == request.ContactId && e.TenantId == request.TenantId)
            .OrderBy(e => e.Timestamp)
            .ToListAsync(cancellationToken);

        var campaignIds = recipientEntries
            .Select(r => r.CampaignId)
            .Union(contactEvents.Select(e => e.CampaignId))
            .Distinct()
            .ToList();

        if (campaignIds.Count == 0)
        {
            return [];
        }

        var recipientCreatedByCampaign = recipientEntries
            .GroupBy(r => r.CampaignId)
            .ToDictionary(g => g.Key, g => g.Min(x => x.CreatedAt));

        var eventsByCampaign = contactEvents
            .GroupBy(e => e.CampaignId)
            .ToDictionary(g => g.Key, g => g.ToList());

        List<ContactCampaignEngagementResponse> results = [with(capacity: campaignIds.Count)];

        foreach (var campaignId in campaignIds)
        {
            eventsByCampaign.TryGetValue(campaignId, out var events);
            events ??= [];

            var sentEvent = events
                .Where(e => e.EventType == AnalyticsEventType.EmailSent)
                .OrderByDescending(e => e.Timestamp)
                .FirstOrDefault();

            var failedEvent = events
                .Where(e => e.EventType == AnalyticsEventType.EmailFailed)
                .OrderByDescending(e => e.Timestamp)
                .FirstOrDefault();

            var openEvents = events
                .Where(e => e.EventType == AnalyticsEventType.EmailOpened)
                .OrderBy(e => e.Timestamp)
                .ToList();

            var clickEvents = events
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

            recipientCreatedByCampaign.TryGetValue(campaignId, out var recipientCreatedAt);
            var campaignDate = sentEvent?.Timestamp
                ?? failedEvent?.Timestamp
                ?? (recipientCreatedAt != default ? recipientCreatedAt : DateTimeOffset.UtcNow);

            var openTimestamps = openEvents
                .Select(e => e.Timestamp)
                .ToList();

            var clickedLinks = clickEvents
                .GroupBy(e => e.Url ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .Where(g => !string.IsNullOrWhiteSpace(g.Key))
                .Select(g =>
                {
                    var ordered = g.OrderBy(x => x.Timestamp).ToList();
                    return new ContactCampaignLinkClickResponse(
                        LinkId: ordered[0].LinkId,
                        Url: g.Key,
                        ClickCount: ordered.Count,
                        FirstClickedAt: ordered[0].Timestamp,
                        LastClickedAt: ordered[^1].Timestamp,
                        ClickTimestamps: ordered.Select(x => x.Timestamp).ToList());
                })
                .OrderByDescending(l => l.LastClickedAt)
                .ToList();

            results.Add(new ContactCampaignEngagementResponse(
                CampaignId: campaignId,
                DeliveryStatus: deliveryStatus,
                SentAt: sentEvent?.Timestamp ?? failedEvent?.Timestamp,
                CampaignCreatedAt: campaignDate,
                HasOpened: openEvents.Count > 0,
                OpenCount: openEvents.Count,
                FirstOpenedAt: openEvents.Count > 0 ? openEvents[0].Timestamp : null,
                LastOpenedAt: openEvents.Count > 0 ? openEvents[^1].Timestamp : null,
                OpenTimestamps: openTimestamps,
                HasClicked: clickEvents.Count > 0,
                TotalClicks: clickEvents.Count,
                LastClickedAt: clickEvents.Count > 0 ? clickEvents[^1].Timestamp : null,
                ClickedLinks: clickedLinks));
        }

        return results
            .OrderByDescending(r => r.CampaignCreatedAt)
            .ToList();
    }
}
