using Google.Protobuf.WellKnownTypes;

using Grpc.Core;

using InboxHero.SegmentationService.Grpc.Protos.Segments;

using Microsoft.AspNetCore.Authorization;

namespace InboxHero.SegmentationService.Grpc.Services;

public sealed class SegmentContactsGrpcService(
    ISegmentRepository segmentRepository,
    ILogger<SegmentContactsGrpcService> logger) : ListSegmentContactsService.ListSegmentContactsServiceBase
{
    private readonly ISegmentRepository _segmentRepository = segmentRepository;
    private readonly ILogger<SegmentContactsGrpcService> _logger = logger;

    [AllowAnonymous]
    public override async Task<ListSegmentContactsResponse> ListSegmentContacts(
        ListSegmentContactsRequest request,
        ServerCallContext context)
    {
        _logger.LogInformation(
            "Getting contacts for segment {SegmentId} and tenant {TenantId}",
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

        var page = request.Page < 1 ? 1 : request.Page;
        var pageSize = request.PageSize < 1 ? 50 : Math.Min(request.PageSize, 500);

        var segment = await _segmentRepository.GetByIdAsync(tenantId, segmentId, context.CancellationToken);
        if (segment is null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Segment with ID {segmentId} not found for tenant {tenantId}"));
        }

        var result = await _segmentRepository.GetContactsInSegmentAsync(segment, page, pageSize, context.CancellationToken);

        var response = new ListSegmentContactsResponse
        {
            TotalCount = result.TotalCount,
            Page = result.Page,
            PageSize = result.PageSize
        };

        response.Contacts.AddRange(result.Items.Select(c => new Contact
        {
            Id = c.Id.ToString(),
            TenantId = c.TenantId.ToString(),
            Email = c.Email,
            FirstName = c.FirstName ?? string.Empty,
            LastName = c.LastName ?? string.Empty,
            CreatedAt = Timestamp.FromDateTime(DateTime.SpecifyKind(c.CreatedAt, DateTimeKind.Utc)),
            LastModifiedAt = c.LastModifiedAt.HasValue
                ? Timestamp.FromDateTime(DateTime.SpecifyKind(c.LastModifiedAt.Value, DateTimeKind.Utc))
                : null
        }));

        _logger.LogInformation(
            "Found {Count} contacts in segment {SegmentId}",
            response.Contacts.Count,
            request.SegmentId);

        return response;
    }
}
