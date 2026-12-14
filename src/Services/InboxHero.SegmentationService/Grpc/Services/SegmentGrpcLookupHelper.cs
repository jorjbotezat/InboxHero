namespace InboxHero.SegmentationService.Grpc.Services;

internal static class SegmentGrpcLookupHelper
{
    internal static async Task<Segment> LoadSegmentOrThrowAsync(
        SegmentationServiceDbContext dbContext,
        string rawSegmentId,
        string rawTenantId,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(rawSegmentId, out var segmentId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid segment ID format"));
        }

        if (!Guid.TryParse(rawTenantId, out var tenantId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid tenant ID format"));
        }

        var segment = await dbContext.Segments
            .AsNoTracking()
            .WithTenantPartitionKey(dbContext, tenantId)
            .FirstOrDefaultAsync(s => s.Id == segmentId && s.TenantId == tenantId, cancellationToken);

        return segment ?? throw new RpcException(
            new Status(StatusCode.NotFound, $"Segment with ID {segmentId} not found for tenant {tenantId}"));
    }
}
