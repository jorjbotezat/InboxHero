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

        var segment = await SegmentGrpcLookupHelper.LoadSegmentOrThrowAsync(
            dbContext,
            request.SegmentId,
            request.TenantId,
            context.CancellationToken);

        return new GetSegmentResponse
        {
            SegmentId = segment.Id.ToString(),
            TenantId = segment.TenantId.ToString(),
            Name = segment.Name,
            CriteriaJson = JsonSerializer.Serialize(segment.Criteria, JsonOptions)
        };
    }
}
