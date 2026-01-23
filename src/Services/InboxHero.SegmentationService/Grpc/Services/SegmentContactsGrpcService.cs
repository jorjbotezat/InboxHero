using Google.Protobuf.WellKnownTypes;

using Grpc.Core;

using InboxHero.SegmentationService.Grpc.Protos.Segments;

using Microsoft.AspNetCore.Authorization;

namespace InboxHero.SegmentationService.Grpc.Services;

public sealed class SegmentContactsGrpcService(
    SegmentationServiceDbContext dbContext,
    ISegmentSearchService searchService,
    ILogger<SegmentContactsGrpcService> logger) : ListSegmentContactsService.ListSegmentContactsServiceBase
{
    [AllowAnonymous]
    public override async Task<ListSegmentContactsResponse> ListSegmentContacts(
        ListSegmentContactsRequest request,
        ServerCallContext context)
    {
        logger.LogInformation(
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

        var segment = await dbContext.Segments
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == segmentId && s.TenantId == tenantId, context.CancellationToken);

        if (segment is null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Segment with ID {segmentId} not found for tenant {tenantId}"));
        }

        var result = await searchService.GetContactsAsync(segment, page, pageSize, context.CancellationToken);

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

        logger.LogInformation(
            "Found {Count} contacts in segment {SegmentId}",
            response.Contacts.Count,
            request.SegmentId);

        return response;
    }

    [AllowAnonymous]
    public override async Task StreamSegmentContacts(
        StreamSegmentContactsRequest request,
        IServerStreamWriter<Contact> responseStream,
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
                    break;

                var contact = new Contact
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
                };

                await responseStream.WriteAsync(contact, context.CancellationToken);
                contactCount++;
            }

            if (batch.Items.Count < batchSize || contactCount >= batch.TotalCount)
                break;

            page++;
        }

        logger.LogInformation(
            "Streamed {Count} contacts for segment {SegmentId}",
            contactCount,
            request.SegmentId);
    }
}
