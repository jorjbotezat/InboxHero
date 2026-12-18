namespace InboxHero.AnalyticsService.Grpc.Services;

public sealed class EngagementGrpcService(AnalyticsDbContext dbContext) : EngagementExport.EngagementExportBase
{
    public override async Task StreamEngagement(
        StreamEngagementRequest request,
        IServerStreamWriter<EngagementEventResponse> responseStream,
        ServerCallContext context)
    {
        var engagementEvents = BuildFilteredQuery(request)
            .OrderBy(e => e.Timestamp)
            .AsAsyncEnumerable();

        var idBuffer = new byte[16];

        await foreach (var e in engagementEvents.WithCancellation(context.CancellationToken))
        {
            var response = MapToResponse(e, idBuffer);
            await responseStream.WriteAsync(response, context.CancellationToken);
        }
    }

    private IQueryable<AnalyticsEvent> BuildFilteredQuery(StreamEngagementRequest request)
    {
        var query = dbContext.AnalyticsEvents
            .AsNoTracking()
            .Where(e =>
                e.EventType == AnalyticsEventType.EmailOpened ||
                e.EventType == AnalyticsEventType.LinkClicked ||
                e.EventType == AnalyticsEventType.EmailSent ||
                e.EventType == AnalyticsEventType.EmailFailed);

        if (!string.IsNullOrEmpty(request.CampaignId) && Guid.TryParse(request.CampaignId, out var campaignId))
        {
            query = query.Where(e => e.CampaignId == campaignId);
        }

        if (request.TenantId is { Length: 16 })
        {
            var tenantId = new Guid(request.TenantId.Span);
            query = query.Where(e => e.TenantId == tenantId);
        }

        return query;
    }

    private static EngagementEventResponse MapToResponse(AnalyticsEvent e, byte[] idBuffer)
    {
        var response = new EngagementEventResponse
        {
            EventType = e.EventType.ToString(),
            Timestamp = Timestamp.FromDateTimeOffset(e.Timestamp),
            CampaignId = ToByteString(e.CampaignId, "campaign", idBuffer),
            ContactId = ToByteString(e.ContactId, "contact", idBuffer),
            TenantId = ToByteString(e.TenantId, "tenant", idBuffer),
        };

        if (e.Url is not null)
        {
            response.Url = e.Url;
        }

        if (e.LinkId.HasValue)
        {
            response.LinkId = ToByteString(e.LinkId.Value, "link", idBuffer);
        }

        return response;
    }

    private static ByteString ToByteString(Guid id, string label, byte[] idBuffer)
    {
        if (!id.TryWriteBytes(idBuffer))
        {
            throw new InvalidOperationException($"Failed to serialize {label} ID {id}");
        }

        return ByteString.CopyFrom(idBuffer);
    }
}
