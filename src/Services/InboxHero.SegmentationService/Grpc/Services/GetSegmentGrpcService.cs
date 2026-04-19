using System.Text.Json;
using System.Text.Json.Serialization;

using Grpc.Core;

using InboxHero.SegmentationService.Grpc.Protos.Segments;

using Microsoft.AspNetCore.Authorization;

namespace InboxHero.SegmentationService.Grpc.Services;

public sealed class GetSegmentGrpcService(
    SegmentationServiceDbContext dbContext,
    ILogger<GetSegmentGrpcService> logger) : GetSegmentService.GetSegmentServiceBase
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [AllowAnonymous]
    public override async Task<GetSegmentResponse> GetSegment(
        GetSegmentRequest request,
        ServerCallContext context)
    {
        logger.LogInformation(
            "Getting segment {SegmentId} for tenant {TenantId}",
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

        return new GetSegmentResponse
        {
            SegmentId = segment.Id.ToString(),
            TenantId = segment.TenantId.ToString(),
            Name = segment.Name,
            CriteriaJson = JsonSerializer.Serialize(segment.Criteria, JsonOptions)
        };
    }
}
