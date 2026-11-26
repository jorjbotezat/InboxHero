using System.Runtime.InteropServices;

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
        var recipientsQuery = BuildFilteredRecipientsQuery(request);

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
        var eventsByContact = await LoadEventsByContactAsync(
            request.CampaignId,
            request.TenantId,
            pageContactIds,
            cancellationToken);

        var items = pageRecipients
            .Select(r => BuildRecipientResponse(r, eventsByContact))
            .ToList();

        return PaginatedResult<CampaignRecipientEngagementResponse>.Create(items, page, pageSize, totalCount);
    }

    private IQueryable<CampaignRecipient> BuildFilteredRecipientsQuery(GetCampaignRecipientsQuery request)
    {
        var recipientsQuery = db.CampaignRecipients
            .AsNoTracking()
            .Where(r => r.CampaignId == request.CampaignId && r.TenantId == request.TenantId);

        var targetEventType = ResolveFilterEventType(request.Filter);
        if (!targetEventType.HasValue)
        {
            return recipientsQuery;
        }

        var eventTypeValue = targetEventType.Value;
        var matchingContactIds = db.AnalyticsEvents
            .AsNoTracking()
            .Where(e =>
                e.CampaignId == request.CampaignId &&
                e.TenantId == request.TenantId &&
                e.EventType == eventTypeValue)
            .Select(e => e.ContactId)
            .Distinct();

        return recipientsQuery.Where(r => matchingContactIds.Contains(r.ContactId));
    }

    private static AnalyticsEventType? ResolveFilterEventType(string? filter)
    {
        var normalizedFilter = filter?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(normalizedFilter) || normalizedFilter == "all")
        {
            return null;
        }

        return normalizedFilter switch
        {
            "sent" or "reached" => AnalyticsEventType.EmailSent,
            "opened" => AnalyticsEventType.EmailOpened,
            "clicked" => AnalyticsEventType.LinkClicked,
            "failed" => AnalyticsEventType.EmailFailed,
            _ => null
        };
    }

    private async Task<Dictionary<Guid, List<AnalyticsEvent>>> LoadEventsByContactAsync(
        Guid campaignId,
        Guid tenantId,
        List<Guid> contactIds,
        CancellationToken cancellationToken)
    {
        var pageEvents = await db.AnalyticsEvents
            .AsNoTracking()
            .Where(e =>
                e.CampaignId == campaignId &&
                e.TenantId == tenantId &&
                contactIds.Contains(e.ContactId))
            .ToListAsync(cancellationToken);

        return pageEvents
            .GroupBy(e => e.ContactId)
            .ToDictionary(g => g.Key, g => g.ToList());
    }

    private static CampaignRecipientEngagementResponse BuildRecipientResponse(
        CampaignRecipient recipient,
        Dictionary<Guid, List<AnalyticsEvent>> eventsByContact)
    {
        var contact = DeserializeContact(recipient.ContactContent);
        var contactEvents = eventsByContact.GetValueOrDefault(recipient.ContactId) ?? [];
        var summary = ContactEngagementAggregator.Summarize(CollectionsMarshal.AsSpan(contactEvents));

        return new CampaignRecipientEngagementResponse(
            ContactId: recipient.ContactId,
            Email: contact?.Email ?? string.Empty,
            FirstName: contact?.FirstName,
            LastName: contact?.LastName,
            Company: contact?.Company,
            DeliveryStatus: summary.DeliveryStatus,
            SentAt: summary.SentAt,
            OpenCount: summary.OpenEvents.Count,
            FirstOpenedAt: summary.FirstOpenedAt,
            LastOpenedAt: summary.LastOpenedAt,
            ClickCount: summary.ClickEvents.Count,
            LastClickedAt: summary.LastClickedAt,
            ClickedUrls: summary.ClickedUrls);
    }

    private static ContactSearchDocument? DeserializeContact(string? contactContent)
    {
        if (string.IsNullOrWhiteSpace(contactContent))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<ContactSearchDocument>(contactContent, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
