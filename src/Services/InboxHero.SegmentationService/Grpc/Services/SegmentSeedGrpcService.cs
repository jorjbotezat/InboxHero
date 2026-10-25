using Grpc.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using InboxHero.SegmentationService.Domain;
using InboxHero.SegmentationService.Infrastructure.DbContexts;

namespace InboxHero.SegmentationService.Grpc.Services;

/// <summary>
/// Development-only gRPC service for seeding demo segments.
/// </summary>
[AllowAnonymous]
public sealed class SegmentSeedGrpcService(
    SegmentationServiceDbContext dbContext,
    ISegmentSearchService searchService,
    ILogger<SegmentSeedGrpcService> logger,
    IHostEnvironment? environment = null) : SegmentSeedGrpc.SegmentSeedGrpcBase
{
    public override async Task<SeedSegmentsResponse> SeedSegments(
        SeedSegmentsRequest request,
        ServerCallContext context)
    {
        if (environment is not null && !environment.IsDevelopment())
        {
            throw new RpcException(new Status(StatusCode.PermissionDenied, "Seed gRPC endpoints are only available in the Development environment."));
        }

        if (!Guid.TryParse(request.TenantId, out var tenantId) || tenantId == Guid.Empty)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Valid TenantId is required."));
        }

        logger.LogInformation("Seeding segments for tenant {TenantId}...", tenantId);

        try
        {
            var existingSegmentNames = await dbContext.Segments
                .Where(s => s.TenantId == tenantId)
                .Select(s => s.Name)
                .ToListAsync(context.CancellationToken);

            var segmentsToCreate = new List<Segment>();

            // Segment 1: Enterprise VIP Customers
            const string seg1Name = "Enterprise VIP Customers";
            if (!existingSegmentNames.Contains(seg1Name, StringComparer.OrdinalIgnoreCase))
            {
                var criteria1 = new Criteria(
                    segmentOperation: SegmentOperation.And,
                    subCriteria:
                    [
                        new Criteria(
                            field: "customFields.string.subscription_tier",
                            value: "Enterprise",
                            operation: CriteriaOperation.Equals),
                        new Criteria(
                            field: "customFields.boolean.is_vip",
                            value: "true",
                            operation: CriteriaOperation.Equals)
                    ]);

                var seg1 = new Segment(tenantId, seg1Name, criteria1);
                var count1 = await searchService.GetContactCountAsync(seg1, context.CancellationToken);
                seg1.SetContactCount(count1);
                seg1.ClearDomainEvents();
                segmentsToCreate.Add(seg1);
            }

            // Segment 2: High Lifetime Value Contacts
            const string seg2Name = "High Lifetime Value Contacts";
            if (!existingSegmentNames.Contains(seg2Name, StringComparer.OrdinalIgnoreCase))
            {
                var criteria2 = new Criteria(
                    field: "customFields.number.lifetime_value",
                    value: "1000",
                    operation: CriteriaOperation.GreaterThan);

                var seg2 = new Segment(tenantId, seg2Name, criteria2);
                var count2 = await searchService.GetContactCountAsync(seg2, context.CancellationToken);
                seg2.SetContactCount(count2);
                seg2.ClearDomainEvents();
                segmentsToCreate.Add(seg2);
            }

            // Segment 3: European Pro & Enterprise Subscribers
            const string seg3Name = "European Pro & Enterprise Subscribers";
            if (!existingSegmentNames.Contains(seg3Name, StringComparer.OrdinalIgnoreCase))
            {
                var criteria3 = new Criteria(
                    segmentOperation: SegmentOperation.And,
                    subCriteria:
                    [
                        new Criteria(
                            segmentOperation: SegmentOperation.Or,
                            subCriteria:
                            [
                                new Criteria(field: "customFields.string.country", value: "Germany", operation: CriteriaOperation.Equals),
                                new Criteria(field: "customFields.string.country", value: "France", operation: CriteriaOperation.Equals),
                                new Criteria(field: "customFields.string.country", value: "United Kingdom", operation: CriteriaOperation.Equals),
                                new Criteria(field: "customFields.string.country", value: "Spain", operation: CriteriaOperation.Equals),
                                new Criteria(field: "customFields.string.country", value: "Italy", operation: CriteriaOperation.Equals)
                            ]),
                        new Criteria(
                            segmentOperation: SegmentOperation.Or,
                            subCriteria:
                            [
                                new Criteria(field: "customFields.string.subscription_tier", value: "Pro", operation: CriteriaOperation.Equals),
                                new Criteria(field: "customFields.string.subscription_tier", value: "Enterprise", operation: CriteriaOperation.Equals)
                            ])
                    ]);

                var seg3 = new Segment(tenantId, seg3Name, criteria3);
                var count3 = await searchService.GetContactCountAsync(seg3, context.CancellationToken);
                seg3.SetContactCount(count3);
                seg3.ClearDomainEvents();
                segmentsToCreate.Add(seg3);
            }

            if (segmentsToCreate.Count > 0)
            {
                dbContext.Segments.AddRange(segmentsToCreate);
                await dbContext.SaveChangesAsync(context.CancellationToken);
            }

            logger.LogInformation("Successfully seeded {Count} segments for tenant {TenantId}.", segmentsToCreate.Count, tenantId);

            return new SeedSegmentsResponse
            {
                Success = true,
                SegmentsCreated = segmentsToCreate.Count,
                Message = $"Successfully seeded {segmentsToCreate.Count} demo segments."
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to seed segments for tenant {TenantId}", tenantId);
            return new SeedSegmentsResponse
            {
                Success = false,
                SegmentsCreated = 0,
                Message = $"Error seeding segments: {ex.Message}"
            };
        }
    }
}
