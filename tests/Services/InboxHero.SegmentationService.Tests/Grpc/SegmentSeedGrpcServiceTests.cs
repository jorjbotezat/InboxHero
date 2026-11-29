using FluentAssertions;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using InboxHero.SegmentationService.Domain;
using InboxHero.SegmentationService.Grpc;
using InboxHero.SegmentationService.Grpc.Services;
using InboxHero.SegmentationService.Infrastructure.DbContexts;
using Xunit;

namespace InboxHero.SegmentationService.Tests.Grpc;

public sealed class SegmentSeedGrpcServiceTests
{
    private static SegmentationServiceDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<SegmentationServiceDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new SegmentationServiceDbContext(options);
    }

    [Fact]
    public async Task SeedSegments_ValidTenant_CreatesThreeSegmentsWithCounts()
    {
        // Arrange
        using var dbContext = CreateDbContext();
        var searchService = Substitute.For<ISegmentSearchService>();
        searchService.GetContactCountAsync(Arg.Any<Segment>(), Arg.Any<CancellationToken>())
            .Returns(42);

        var service = new SegmentSeedGrpcService(dbContext, searchService, NullLogger<SegmentSeedGrpcService>.Instance);
        var tenantId = Guid.NewGuid();

        var request = new SeedSegmentsRequest
        {
            TenantId = tenantId.ToString()
        };

        // Act
        var response = await service.SeedSegments(request, CreateTestCallContext());

        // Assert
        response.Success.Should().BeTrue();
        response.SegmentsCreated.Should().Be(3);

        var savedSegments = await dbContext.Segments.Where(s => s.TenantId == tenantId).ToListAsync(cancellationToken: TestContext.Current.CancellationToken);
        savedSegments.Should().HaveCount(3);
        savedSegments.Select(s => s.Name).Should().Contain([
            "Enterprise VIP Customers",
            "High Lifetime Value Contacts",
            "European Pro & Enterprise Subscribers"
        ]);

        foreach (var seg in savedSegments)
        {
            seg.ContactCount.Should().Be(42);
        }

        await searchService.Received(3).GetContactCountAsync(Arg.Any<Segment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SeedSegments_InvalidTenantId_ThrowsRpcException()
    {
        // Arrange
        using var dbContext = CreateDbContext();
        var searchService = Substitute.For<ISegmentSearchService>();
        var service = new SegmentSeedGrpcService(dbContext, searchService, NullLogger<SegmentSeedGrpcService>.Instance);

        var request = new SeedSegmentsRequest
        {
            TenantId = "invalid-guid"
        };

        // Act
        var act = () => service.SeedSegments(request, CreateTestCallContext());

        // Assert
        await act.Should().ThrowAsync<RpcException>()
            .Where(ex => ex.StatusCode == StatusCode.InvalidArgument);
    }

    private static ServerCallContext CreateTestCallContext() => new TestServerCallContext();

    private sealed class TestServerCallContext : ServerCallContext
    {
        protected override string MethodCore => "TestMethod";
        protected override string HostCore => "localhost";
        protected override string PeerCore => "127.0.0.1";
        protected override DateTime DeadlineCore => DateTime.MaxValue;
        protected override Metadata RequestHeadersCore => [];
        protected override CancellationToken CancellationTokenCore => CancellationToken.None;
        protected override Metadata ResponseTrailersCore => [];
        protected override Status StatusCore { get; set; }
        protected override WriteOptions? WriteOptionsCore { get; set; }
        protected override AuthContext AuthContextCore => new(null, new Dictionary<string, List<AuthProperty>>());
        protected override ContextPropagationToken CreatePropagationTokenCore(ContextPropagationOptions? options) => throw new NotImplementedException();
        protected override Task WriteResponseHeadersAsyncCore(Metadata responseHeaders) => Task.CompletedTask;
    }
}
