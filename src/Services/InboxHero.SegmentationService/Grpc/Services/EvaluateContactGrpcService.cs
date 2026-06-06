using Grpc.Core;

using InboxHero.SegmentationService.Grpc.Protos.Segments;

using Microsoft.AspNetCore.Authorization;

namespace InboxHero.SegmentationService.Grpc.Services;

public sealed class EvaluateContactGrpcService(
    SegmentationServiceDbContext dbContext,
    ISegmentSearchService searchService,
    ILogger<EvaluateContactGrpcService> logger) : EvaluateContactService.EvaluateContactServiceBase
{
    [AllowAnonymous]
    public override async Task<EvaluateContactResponse> EvaluateContact(
        EvaluateContactRequest request,
        ServerCallContext context)
    {
        logger.LogInformation(
            "Evaluating contact {ContactId} against segment {SegmentId} for tenant {TenantId}",
            request.ContactId,
            request.SegmentId,
            request.TenantId);

        if (!Guid.TryParse(request.SegmentId, out var segmentId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid segment ID format"));
        }

        if (!Guid.TryParse(request.ContactId, out var contactId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid contact ID format"));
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

        var matches = await searchService.MatchesContactAsync(segment, contactId, context.CancellationToken);

        return new EvaluateContactResponse
        {
            Matches = matches
        };
    }
}
