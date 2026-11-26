using System.Runtime.InteropServices;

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

        return campaignIds
            .Select(id => BuildCampaignEngagement(id, recipientCreatedByCampaign, eventsByCampaign))
            .OrderByDescending(r => r.CampaignCreatedAt)
            .ToList();
    }

    private static ContactCampaignEngagementResponse BuildCampaignEngagement(
        Guid campaignId,
        Dictionary<Guid, DateTimeOffset> recipientCreatedByCampaign,
        Dictionary<Guid, List<AnalyticsEvent>> eventsByCampaign)
    {
        var events = eventsByCampaign.GetValueOrDefault(campaignId) ?? [];
        var summary = ContactEngagementAggregator.Summarize(CollectionsMarshal.AsSpan(events));

        recipientCreatedByCampaign.TryGetValue(campaignId, out var recipientCreatedAt);
        var campaignDate = summary.SentAt
            ?? (recipientCreatedAt != default ? recipientCreatedAt : DateTimeOffset.UtcNow);

        var openTimestamps = summary.OpenEvents
            .Select(e => e.Timestamp)
            .ToList();

        return new ContactCampaignEngagementResponse(
            CampaignId: campaignId,
            DeliveryStatus: summary.DeliveryStatus,
            SentAt: summary.SentAt,
            CampaignCreatedAt: campaignDate,
            HasOpened: summary.OpenEvents.Count > 0,
            OpenCount: summary.OpenEvents.Count,
            FirstOpenedAt: summary.FirstOpenedAt,
            LastOpenedAt: summary.LastOpenedAt,
            OpenTimestamps: openTimestamps,
            HasClicked: summary.ClickEvents.Count > 0,
            TotalClicks: summary.ClickEvents.Count,
            LastClickedAt: summary.LastClickedAt,
            ClickedLinks: BuildClickedLinks(CollectionsMarshal.AsSpan(summary.ClickEvents)));
    }

    private static List<ContactCampaignLinkClickResponse> BuildClickedLinks(
        ReadOnlySpan<AnalyticsEvent> clickEvents)
    {
        var byUrl = new Dictionary<string, List<AnalyticsEvent>>(StringComparer.OrdinalIgnoreCase);
        foreach (var click in clickEvents)
        {
            if (string.IsNullOrWhiteSpace(click.Url))
            {
                continue;
            }

            if (!byUrl.TryGetValue(click.Url, out var group))
            {
                group = [];
                byUrl[click.Url] = group;
            }

            group.Add(click);
        }

        return byUrl
            .Select(kvp => new ContactCampaignLinkClickResponse(
                LinkId: kvp.Value[0].LinkId,
                Url: kvp.Key,
                ClickCount: kvp.Value.Count,
                FirstClickedAt: kvp.Value[0].Timestamp,
                LastClickedAt: kvp.Value[^1].Timestamp,
                ClickTimestamps: kvp.Value.Select(x => x.Timestamp).ToList()))
            .OrderByDescending(l => l.LastClickedAt)
            .ToList();
    }
}
