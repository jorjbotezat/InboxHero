using Grpc.Core;

using InboxHero.SegmentationService.Grpc.Protos.Segments;

using Microsoft.AspNetCore.Authorization;

namespace InboxHero.SegmentationService.Grpc.Services;

public sealed class SegmentContactsGrpcService(
    SegmentationServiceDbContext dbContext,
    ISegmentSearchService searchService,
    ILogger<SegmentContactsGrpcService> logger) : ListSegmentContactsService.ListSegmentContactsServiceBase
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [AllowAnonymous]
    public override async Task StreamSegmentContacts(
        StreamSegmentContactsRequest request,
        IServerStreamWriter<ContactContent> responseStream,
        ServerCallContext context)
    {
        logger.LogInformation(
            "Streaming contacts for segment {SegmentId} and tenant {TenantId}",
            request.SegmentId,
            request.TenantId);

        if (!Guid.TryParse(request.SegmentId, out var segmentId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid segment ID format"));
        }

        if (!Guid.TryParse(request.TenantId, out var tenantId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid tenant ID format"));
        }

        var segment = await dbContext.Segments
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == segmentId && s.TenantId == tenantId, context.CancellationToken);

        if (segment is null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Segment with ID {segmentId} not found for tenant {tenantId}"));
        }

        const int batchSize = 500;
        var page = 1;
        var contactCount = 0;

        while (!context.CancellationToken.IsCancellationRequested)
        {
            var batch = await searchService.GetContactsAsync(segment, page, batchSize, context.CancellationToken);

            foreach (var c in batch.Items)
            {
                if (context.CancellationToken.IsCancellationRequested)
                {
                    break;
                }

                var contact = new ContactContent
                {
                    Id = c.Id.ToString(),
                    TenantId = c.TenantId.ToString(),
                    ContentJson = JsonSerializer.Serialize(c, JsonOptions)
                };

                await responseStream.WriteAsync(contact, context.CancellationToken);
                contactCount++;
            }

            if (batch.Items.Count < batchSize || contactCount >= batch.TotalCount)
            {
                break;
            }

            page++;
        }

        logger.LogInformation(
            "Streamed {Count} contacts for segment {SegmentId}",
            contactCount,
            request.SegmentId);
    }
}
