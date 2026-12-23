namespace InboxHero.AnalyticsService.Grpc.Services;

public sealed class JourneyEngagementGrpcService(
    AnalyticsDbContext dbContext,
    ILogger<JourneyEngagementGrpcService> logger)
    : JourneyEngagementService.JourneyEngagementServiceBase
{
    public override async Task<CheckContactsEngagementResponse> CheckContactsEngagement(
        CheckContactsEngagementRequest request,
        ServerCallContext context)
    {
        var tenantId = ParseRequiredGuid(request.TenantId, nameof(request.TenantId));
        var campaignId = ParseRequiredGuid(request.CampaignId, nameof(request.CampaignId));
        var contactIds = ParseContactIds(request.ContactIds);

        var response = new CheckContactsEngagementResponse();
        if (contactIds.Count == 0)
        {
            return response;
        }

        var (eventType, requiredLinkId) = ResolveCheckFilter(request.CheckType, request.LinkId);

        var query = dbContext.AnalyticsEvents
            .AsNoTracking()
            .Where(e =>
                e.TenantId == tenantId &&
                e.CampaignId == campaignId &&
                e.EventType == eventType &&
                contactIds.Contains(e.ContactId));

        if (requiredLinkId.HasValue)
        {
            query = query.Where(e => e.LinkId == requiredLinkId.Value);
        }

        var matched = await query
            .Select(e => e.ContactId)
            .Distinct()
            .ToListAsync(context.CancellationToken);

        foreach (var contactId in matched)
        {
            response.MatchedContactIds.Add(contactId.ToString());
        }

        return response;
    }

    public override async Task StreamDeliveredCampaignContacts(
        StreamDeliveredCampaignContactsRequest request,
        IServerStreamWriter<DeliveredCampaignContactItem> responseStream,
        ServerCallContext context)
    {
        var tenantId = ParseRequiredGuid(request.TenantId, nameof(request.TenantId));
        var campaignId = ParseRequiredGuid(request.CampaignId, nameof(request.CampaignId));

        var deliveredContactIds = dbContext.AnalyticsEvents
            .AsNoTracking()
            .Where(e =>
                e.TenantId == tenantId &&
                e.CampaignId == campaignId &&
                e.EventType == AnalyticsEventType.EmailSent)
            .Select(e => e.ContactId)
            .Distinct()
            .AsAsyncEnumerable();

        var streamed = 0;
        await foreach (var contactId in deliveredContactIds.WithCancellation(context.CancellationToken))
        {
            await responseStream.WriteAsync(
                new DeliveredCampaignContactItem { ContactId = contactId.ToString() },
                context.CancellationToken);
            streamed++;
        }

        logger.LogInformation(
            "Streamed {Count} delivered contacts for CampaignId={CampaignId} TenantId={TenantId}",
            streamed, campaignId, tenantId);
    }

    private static (AnalyticsEventType EventType, Guid? LinkId) ResolveCheckFilter(
        EngagementCheckType checkType,
        string? linkIdRaw) =>
        checkType switch
        {
            EngagementCheckType.EmailSent => (AnalyticsEventType.EmailSent, null),
            EngagementCheckType.EmailOpened => (AnalyticsEventType.EmailOpened, null),
            EngagementCheckType.LinkClicked => (AnalyticsEventType.LinkClicked, null),
            EngagementCheckType.SpecificLinkClicked => (
                AnalyticsEventType.LinkClicked,
                ParseRequiredGuid(linkIdRaw ?? string.Empty, nameof(CheckContactsEngagementRequest.LinkId))),
            _ => throw new RpcException(new Status(StatusCode.InvalidArgument, $"Unsupported check type: {checkType}."))
        };

    private static Guid ParseRequiredGuid(string value, string fieldName) =>
        Guid.TryParse(value, out var parsed) && parsed != Guid.Empty
            ? parsed
            : throw new RpcException(new Status(StatusCode.InvalidArgument, $"Invalid {fieldName}."));

    private static List<Guid> ParseContactIds(IEnumerable<string> rawIds)
    {
        HashSet<Guid> parsedIds = [];
        foreach (var raw in rawIds)
        {
            if (Guid.TryParse(raw, out var id) && id != Guid.Empty)
            {
                parsedIds.Add(id);
            }
        }

        return [.. parsedIds];
    }
}
