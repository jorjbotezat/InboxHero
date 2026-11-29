using System.Threading.Channels;

using FluentAssertions;

using InboxHero.SegmentationService.Domain;
using InboxHero.SegmentationService.Features.Segments.Export.Start;
using InboxHero.SegmentationService.Infrastructure.DbContexts;
using InboxHero.SegmentationService.Infrastructure.Exports;
using InboxHero.Shared.Exceptions;
using InboxHero.Shared.Exports;
using InboxHero.Shared.TenantContext;

using MediatR;

using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

using NSubstitute;

using Xunit;

namespace InboxHero.SegmentationService.Tests.Features.Export;

public sealed class StartSegmentExportTests
{
    [Fact]
    public async Task Handle_ValidSegment_CreatesJobAndEnqueuesWorkItem()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var segment = new Segment(tenantId, "VIP Contacts", new Criteria("email", "@vip.com", CriteriaOperation.Contains));
        segment.SetContactCount(250);
        dbContext.Segments.Add(segment);
        await dbContext.SaveChangesAsync();

        var coordinator = new ExportJobCoordinator();
        var channel = Channel.CreateBounded<SegmentExportWorkItem>(10);
        var handler = new StartSegmentExportCommandHandler(dbContext, coordinator, channel);

        // Act
        var response = await handler.Handle(new StartSegmentExportCommand(tenantId, segment.Id), CancellationToken.None);

        // Assert
        response.JobId.Should().NotBeEmpty();

        var snapshot = coordinator.GetSnapshot(tenantId, response.JobId);
        snapshot.Should().NotBeNull();
        snapshot.Status.Should().Be(ExportJobStatus.Queued);
        snapshot.TotalRows.Should().Be(250);

        channel.Reader.TryRead(out var workItem).Should().BeTrue();
        workItem.Should().Be(new SegmentExportWorkItem(response.JobId, tenantId, segment.Id));
    }

    [Fact]
    public async Task Handle_SegmentWithZeroCount_CreatesJobWithNullTotalRows()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var tenantId = Guid.NewGuid();
        var segment = new Segment(tenantId, "Empty Segment", new Criteria("email", "@none.com", CriteriaOperation.Contains));
        dbContext.Segments.Add(segment);
        await dbContext.SaveChangesAsync();

        var coordinator = new ExportJobCoordinator();
        var channel = Channel.CreateBounded<SegmentExportWorkItem>(10);
        var handler = new StartSegmentExportCommandHandler(dbContext, coordinator, channel);

        // Act
        var response = await handler.Handle(new StartSegmentExportCommand(tenantId, segment.Id), CancellationToken.None);

        // Assert
        var snapshot = coordinator.GetSnapshot(tenantId, response.JobId);
        snapshot.Should().NotBeNull();
        snapshot.TotalRows.Should().BeNull();
    }

    [Fact]
    public async Task Handle_SegmentNotFound_ThrowsNotFoundException()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var coordinator = new ExportJobCoordinator();
        var channel = Channel.CreateBounded<SegmentExportWorkItem>(10);
        var handler = new StartSegmentExportCommandHandler(dbContext, coordinator, channel);

        // Act
        var act = () => handler.Handle(new StartSegmentExportCommand(Guid.NewGuid(), Guid.NewGuid()), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<NotFoundException>();
        channel.Reader.TryRead(out _).Should().BeFalse();
    }

    [Fact]
    public async Task Handle_SegmentBelongsToAnotherTenant_ThrowsNotFoundException()
    {
        // Arrange
        await using var dbContext = CreateDbContext();
        var ownerTenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        var segment = new Segment(ownerTenantId, "Private Segment", new Criteria("email", "@owner.com", CriteriaOperation.Contains));
        dbContext.Segments.Add(segment);
        await dbContext.SaveChangesAsync();

        var coordinator = new ExportJobCoordinator();
        var channel = Channel.CreateBounded<SegmentExportWorkItem>(10);
        var handler = new StartSegmentExportCommandHandler(dbContext, coordinator, channel);

        // Act
        var act = () => handler.Handle(new StartSegmentExportCommand(otherTenantId, segment.Id), CancellationToken.None);

        // Assert
        await act.Should().ThrowAsync<NotFoundException>();
        channel.Reader.TryRead(out _).Should().BeFalse();
    }

    [Fact]
    public async Task EndpointHandleAsync_ReturnsAcceptedWithStreamLocationAndJobId()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var segmentId = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Is<StartSegmentExportCommand>(c => c.TenantId == tenantId && c.SegmentId == segmentId), Arg.Any<CancellationToken>())
            .Returns(new StartSegmentExportResponse(jobId));

        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(tenantId);

        // Act
        var result = await StartSegmentExportEndpoint.HandleAsync(segmentId, sender, tenantContext, CancellationToken.None);

        // Assert
        result.StatusCode.Should().Be(StatusCodes.Status202Accepted);
        result.Location.Should().Be($"/api/segments/exports/{jobId}/stream");
        result.Value.Should().Be(new StartSegmentExportResponse(jobId));
    }

    private static SegmentationServiceDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<SegmentationServiceDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new SegmentationServiceDbContext(options);
    }
}
