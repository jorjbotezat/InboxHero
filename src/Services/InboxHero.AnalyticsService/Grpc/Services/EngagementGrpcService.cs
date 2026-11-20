using Grpc.Core;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Microsoft.EntityFrameworkCore;

namespace InboxHero.AnalyticsService.Grpc.Services;

public sealed class EngagementGrpcService(AnalyticsDbContext dbContext) : EngagementExport.EngagementExportBase
{
    public override async Task StreamEngagement(
        StreamEngagementRequest request, 
        IServerStreamWriter<EngagementEventResponse> responseStream, 
        ServerCallContext context)
    {
        var query = dbContext.AnalyticsEvents
            .AsNoTracking()
            .Where(e => e.EventType == AnalyticsEventType.EmailOpened || e.EventType == AnalyticsEventType.LinkClicked);

        if (!string.IsNullOrEmpty(request.CampaignId) && Guid.TryParse(request.CampaignId, out var campaignId))
        {
            query = query.Where(e => e.CampaignId == campaignId);
        }

        if (request.TenantId is { Length: 16 })
        {
            var tenantId = new Guid(request.TenantId.Span);
            query = query.Where(e => e.TenantId == tenantId);
        }

        var engagementEvents = query
            .OrderBy(e => e.Timestamp)
            .AsAsyncEnumerable();

        var idBuffer = new byte[16];

        await foreach (var e in engagementEvents.WithCancellation(context.CancellationToken))
        {
            var response = new EngagementEventResponse
            {
                EventType = e.EventType.ToString(),
                Timestamp = Timestamp.FromDateTimeOffset(e.Timestamp),
            };

            if (e.Url is not null)
            {
                response.Url = e.Url;
            }

            if (!e.CampaignId.TryWriteBytes(idBuffer))
            {
                throw new InvalidOperationException($"Failed to serialize campaign ID {e.CampaignId}");
            }

            response.CampaignId = ByteString.CopyFrom(idBuffer);

            if (!e.ContactId.TryWriteBytes(idBuffer))
            {
                throw new InvalidOperationException($"Failed to serialize contact ID {e.ContactId}");
            }

            response.ContactId = ByteString.CopyFrom(idBuffer);

            if (!e.TenantId.TryWriteBytes(idBuffer))
            {
                throw new InvalidOperationException($"Failed to serialize tenant ID {e.TenantId}");
            }

            response.TenantId = ByteString.CopyFrom(idBuffer);

            if (e.LinkId.HasValue)
            {
                if (!e.LinkId.Value.TryWriteBytes(idBuffer))
                {
                    throw new InvalidOperationException($"Failed to serialize link ID {e.LinkId}");
                }

                response.LinkId = ByteString.CopyFrom(idBuffer);
            }

            await responseStream.WriteAsync(response, context.CancellationToken);
        }
    }
}
