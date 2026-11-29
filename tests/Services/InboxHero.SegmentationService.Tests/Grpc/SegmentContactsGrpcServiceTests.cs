using FluentAssertions;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using InboxHero.SegmentationService.Domain;
using InboxHero.SegmentationService.Grpc.Protos.Segments;
using InboxHero.SegmentationService.Grpc.Services;
using InboxHero.SegmentationService.Infrastructure.DbContexts;
using InboxHero.Shared.Contracts.Contacts;
using Xunit;

namespace InboxHero.SegmentationService.Tests.Grpc;

public sealed class SegmentContactsGrpcServiceTests
{
    private static SegmentationServiceDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<SegmentationServiceDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new SegmentationServiceDbContext(options);
    }

    [Fact]
    public async Task StreamSegmentContacts_StreamsAllContactsFromSearchService()
    {
        // Arrange
        using var dbContext = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var criteria = new Criteria(field: "email", value: "@example.com", operation: CriteriaOperation.Contains);
        var segment = new Segment(tenantId, "Test Segment", criteria);
        dbContext.Segments.Add(segment);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var contacts = new List<ContactSearchDocument>
        {
            new() { Id = Guid.NewGuid(), TenantId = tenantId, Email = "a@example.com" },
            new() { Id = Guid.NewGuid(), TenantId = tenantId, Email = "b@example.com" }
        };

        var searchService = Substitute.For<ISegmentSearchService>();
        searchService.StreamContactsAsync(Arg.Any<Segment>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(contacts.ToAsyncEnumerable());

        var service = new SegmentContactsGrpcService(dbContext, searchService, NullLogger<SegmentContactsGrpcService>.Instance);

        var request = new StreamSegmentContactsRequest
        {
            SegmentId = segment.Id.ToString(),
            TenantId = tenantId.ToString()
        };

        var streamWriter = new TestServerStreamWriter<ContactContent>();

        // Act
        await service.StreamSegmentContacts(request, streamWriter, new TestServerCallContext());

        // Assert
        streamWriter.WrittenMessages.Should().HaveCount(2);
        streamWriter.WrittenMessages[0].Id.Should().Be(contacts[0].Id.ToString());
        streamWriter.WrittenMessages[1].Id.Should().Be(contacts[1].Id.ToString());
    }

    [Fact]
    public async Task StreamSegmentContacts_NotFound_ThrowsRpcException()
    {
        // Arrange
        using var dbContext = CreateDbContext();
        var searchService = Substitute.For<ISegmentSearchService>();
        var service = new SegmentContactsGrpcService(dbContext, searchService, NullLogger<SegmentContactsGrpcService>.Instance);

        var request = new StreamSegmentContactsRequest
        {
            SegmentId = Guid.NewGuid().ToString(),
            TenantId = Guid.NewGuid().ToString()
        };

        var streamWriter = new TestServerStreamWriter<ContactContent>();

        // Act
        var act = () => service.StreamSegmentContacts(request, streamWriter, new TestServerCallContext());

        // Assert
        await act.Should().ThrowAsync<RpcException>()
            .Where(ex => ex.StatusCode == StatusCode.NotFound);
    }

    private sealed class TestServerStreamWriter<T> : IServerStreamWriter<T>
    {
        public List<T> WrittenMessages { get; } = [];
        public WriteOptions? WriteOptions { get; set; }

        public Task WriteAsync(T message)
        {
            WrittenMessages.Add(message);
            return Task.CompletedTask;
        }

        public Task WriteAsync(T message, CancellationToken cancellationToken)
        {
            WrittenMessages.Add(message);
            return Task.CompletedTask;
        }
    }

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
