using System.Threading.Channels;

using FluentAssertions;

using InboxHero.AnalyticsService.Features.Exports.StartCampaignExcel;
using InboxHero.AnalyticsService.Features.Exports.StreamExport;
using InboxHero.AnalyticsService.Infrastructure.Exports;
using InboxHero.Shared.Exports;
using InboxHero.Shared.TenantContext;

using MediatR;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

using NSubstitute;

using Xunit;

namespace InboxHero.AnalyticsService.Tests.Exports;

public sealed class CampaignExcelExportEndpointsTests
{
    [Fact]
    public async Task StartCommandHandler_ValidCommand_CreatesJobAndEnqueuesWorkItem()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var coordinator = new ExportJobCoordinator();
        var channel = Channel.CreateBounded<CampaignExcelExportWorkItem>(4);
        var handler = new StartCampaignExcelExportCommandHandler(coordinator, channel);

        // Act
        var response = await handler.Handle(new StartCampaignExcelExportCommand(tenantId, campaignId), CancellationToken.None);

        // Assert
        response.JobId.Should().NotBeEmpty();
        var snapshot = coordinator.GetSnapshot(tenantId, response.JobId);
        snapshot.Should().NotBeNull();
        snapshot.Status.Should().Be(ExportJobStatus.Queued);

        channel.Reader.TryRead(out var workItem).Should().BeTrue();
        workItem.Should().Be(new CampaignExcelExportWorkItem(response.JobId, tenantId, campaignId));
    }

    [Fact]
    public async Task StartEndpoint_HandleAsync_Returns202AcceptedWithJobId()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var sender = Substitute.For<ISender>();
        sender
            .Send(Arg.Is<StartCampaignExcelExportCommand>(c => c.TenantId == tenantId && c.CampaignId == campaignId), Arg.Any<CancellationToken>())
            .Returns(new StartCampaignExcelExportResponse(jobId));

        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(tenantId);

        // Act
        var result = await StartCampaignExcelExportEndpoint.HandleAsync(campaignId, sender, tenantContext, CancellationToken.None);

        // Assert
        result.StatusCode.Should().Be(StatusCodes.Status202Accepted);
        result.Location.Should().Be($"/api/analytics/exports/{jobId}/stream");
        result.Value.Should().Be(new StartCampaignExcelExportResponse(jobId));
    }

    [Fact]
    public void StreamEndpoint_Handle_ReturnsServerSentEventsResult()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var coordinator = new ExportJobCoordinator();
        var created = coordinator.CreateJob(tenantId);
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(tenantId);

        // Act
        var result = StreamCampaignExportEndpoint.Handle(created.JobId, coordinator, tenantContext, CancellationToken.None);

        // Assert
        result.Should().BeOfType<ServerSentEventsResult<ExportJobSnapshot>>();
    }
}
