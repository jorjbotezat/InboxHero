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
        EnsureDevelopmentEnvironment();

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

            var segmentsToCreate = await BuildMissingDemoSegmentsAsync(tenantId, existingSegmentNames, context.CancellationToken);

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

    private void EnsureDevelopmentEnvironment()
    {
        if (environment is not null && !environment.IsDevelopment())
        {
            throw new RpcException(new Status(StatusCode.PermissionDenied, "Seed gRPC endpoints are only available in the Development environment."));
        }
    }

    private async Task<List<Segment>> BuildMissingDemoSegmentsAsync(
        Guid tenantId,
        List<string> existingSegmentNames,
        CancellationToken cancellationToken)
    {
        var definitions = new (string Name, Func<Criteria> BuildCriteria)[]
        {
            ("Enterprise VIP Customers", BuildEnterpriseVipCriteria),
            ("High Lifetime Value Contacts", () => new Criteria(
                field: "customFields.number.lifetime_value",
                value: "1000",
                operation: CriteriaOperation.GreaterThan)),
            ("European Pro & Enterprise Subscribers", BuildEuropeanProEnterpriseCriteria)
        };

        var segmentsToCreate = new List<Segment>();
        foreach (var (name, buildCriteria) in definitions)
        {
            if (existingSegmentNames.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            var segment = new Segment(tenantId, name, buildCriteria());
            var count = await searchService.GetContactCountAsync(segment, cancellationToken);
            segment.SetContactCount(count);
            segment.ClearDomainEvents();
            segmentsToCreate.Add(segment);
        }

        return segmentsToCreate;
    }

    private static Criteria BuildEnterpriseVipCriteria() =>
        new(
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

    private static Criteria BuildEuropeanProEnterpriseCriteria() =>
        new(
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
}
