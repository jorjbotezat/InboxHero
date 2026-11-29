using System.Threading.Channels;

using FluentAssertions;

using InboxHero.AnalyticsService.Features.Exports.DownloadExport;
using InboxHero.AnalyticsService.Features.Exports.StartCampaignExcel;
using InboxHero.AnalyticsService.Features.Exports.StreamExport;
using InboxHero.AnalyticsService.Infrastructure.Exports;
using InboxHero.Shared.Exports;
using InboxHero.Shared.TenantContext;

using MediatR;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Configuration;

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

    [Fact]
    public async Task DownloadEndpoint_ValidSignedQuery_StreamsExcelFile()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var coordinator = new ExportJobCoordinator();
        var created = coordinator.CreateJob(tenantId);
        var fileName = "campaign-report.xlsx";
        var signer = CreateSigner();
        var (expires, sig) = signer.Sign(tenantId, created.JobId, fileName);

        coordinator.MarkCompleted(
            tenantId,
            created.JobId,
            fileName,
            CampaignExcelWorkbookBuilder.ExcelContentType,
            128,
            $"/api/analytics/exports/{created.JobId}/download?tenantId={tenantId}&expires={expires}&sig={sig}",
            DateTimeOffset.UtcNow.AddHours(24),
            10);

        var blobStorage = Substitute.For<IExportBlobStorage>();
        blobStorage
            .OpenReadAsync(tenantId, created.JobId, fileName, Arg.Any<CancellationToken>())
            .Returns(new MemoryStream([1, 2, 3, 4]));

        var anonymousTenant = Substitute.For<ITenantContext>();
        anonymousTenant.TenantId.Returns(Guid.Empty);

        // Act
        var result = await DownloadCampaignExportEndpoint.HandleAsync(
            created.JobId,
            tenantId,
            expires,
            sig,
            coordinator,
            blobStorage,
            signer,
            anonymousTenant,
            CancellationToken.None);

        // Assert
        var fileResult = result.Should().BeOfType<FileStreamHttpResult>().Subject;
        fileResult.ContentType.Should().Be(CampaignExcelWorkbookBuilder.ExcelContentType);
        fileResult.FileDownloadName.Should().Be(fileName);
    }

    [Fact]
    public async Task DownloadEndpoint_InvalidSignature_ReturnsUnauthorized()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var coordinator = new ExportJobCoordinator();
        var created = coordinator.CreateJob(tenantId);
        var fileName = "campaign-report.xlsx";
        var signer = CreateSigner();
        var (expires, _) = signer.Sign(tenantId, created.JobId, fileName);

        coordinator.MarkCompleted(
            tenantId,
            created.JobId,
            fileName,
            CampaignExcelWorkbookBuilder.ExcelContentType,
            128,
            "/download",
            DateTimeOffset.UtcNow.AddHours(24),
            10);

        var blobStorage = Substitute.For<IExportBlobStorage>();
        var anonymousTenant = Substitute.For<ITenantContext>();
        anonymousTenant.TenantId.Returns(Guid.Empty);

        // Act
        var result = await DownloadCampaignExportEndpoint.HandleAsync(
            created.JobId,
            tenantId,
            expires,
            "forged-signature",
            coordinator,
            blobStorage,
            signer,
            anonymousTenant,
            CancellationToken.None);

        // Assert
        result.Should().BeOfType<UnauthorizedHttpResult>();
    }

    [Fact]
    public async Task DownloadEndpoint_AuthenticatedTenantContext_StreamsExcelFile()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var coordinator = new ExportJobCoordinator();
        var created = coordinator.CreateJob(tenantId);
        var fileName = "campaign-report.xlsx";
        var signer = CreateSigner();

        coordinator.MarkCompleted(
            tenantId,
            created.JobId,
            fileName,
            CampaignExcelWorkbookBuilder.ExcelContentType,
            128,
            "/download",
            DateTimeOffset.UtcNow.AddHours(24),
            10);

        var blobStorage = Substitute.For<IExportBlobStorage>();
        blobStorage
            .OpenReadAsync(tenantId, created.JobId, fileName, Arg.Any<CancellationToken>())
            .Returns(new MemoryStream([5, 6, 7]));

        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(tenantId);

        // Act
        var result = await DownloadCampaignExportEndpoint.HandleAsync(
            created.JobId,
            queryTenantId: null,
            expires: null,
            signature: null,
            coordinator,
            blobStorage,
            signer,
            tenantContext,
            CancellationToken.None);

        // Assert
        result.Should().BeOfType<FileStreamHttpResult>();
    }

    [Fact]
    public async Task DownloadEndpoint_UnauthenticatedWithoutQuery_ReturnsUnauthorized()
    {
        // Arrange
        var coordinator = new ExportJobCoordinator();
        var blobStorage = Substitute.For<IExportBlobStorage>();
        var signer = CreateSigner();
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(Guid.Empty);

        // Act
        var result = await DownloadCampaignExportEndpoint.HandleAsync(
            Guid.NewGuid(),
            queryTenantId: null,
            expires: null,
            signature: null,
            coordinator,
            blobStorage,
            signer,
            tenantContext,
            CancellationToken.None);

        // Assert
        result.Should().BeOfType<UnauthorizedHttpResult>();
    }

    [Fact]
    public async Task DownloadEndpoint_MissingJob_ReturnsNotFound()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var coordinator = new ExportJobCoordinator();
        var blobStorage = Substitute.For<IExportBlobStorage>();
        var signer = CreateSigner();
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(tenantId);

        // Act
        var result = await DownloadCampaignExportEndpoint.HandleAsync(
            Guid.NewGuid(),
            queryTenantId: null,
            expires: null,
            signature: null,
            coordinator,
            blobStorage,
            signer,
            tenantContext,
            CancellationToken.None);

        // Assert
        result.Should().BeOfType<NotFound>();
    }

    [Fact]
    public async Task DownloadEndpoint_ExpiredJob_ReturnsGone()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var coordinator = new ExportJobCoordinator();
        var created = coordinator.CreateJob(tenantId);
        var signer = CreateSigner();

        coordinator.MarkCompleted(
            tenantId,
            created.JobId,
            "expired.xlsx",
            CampaignExcelWorkbookBuilder.ExcelContentType,
            100,
            "/download",
            DateTimeOffset.UtcNow.AddMinutes(-5),
            5);

        var blobStorage = Substitute.For<IExportBlobStorage>();
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(tenantId);

        // Act
        var result = await DownloadCampaignExportEndpoint.HandleAsync(
            created.JobId,
            queryTenantId: null,
            expires: null,
            signature: null,
            coordinator,
            blobStorage,
            signer,
            tenantContext,
            CancellationToken.None);

        // Assert
        var statusResult = result.Should().BeOfType<StatusCodeHttpResult>().Subject;
        statusResult.StatusCode.Should().Be(StatusCodes.Status410Gone);
    }

    [Fact]
    public async Task DownloadEndpoint_MissingBlob_ReturnsNotFound()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var coordinator = new ExportJobCoordinator();
        var created = coordinator.CreateJob(tenantId);
        var signer = CreateSigner();

        coordinator.MarkCompleted(
            tenantId,
            created.JobId,
            "missing.xlsx",
            CampaignExcelWorkbookBuilder.ExcelContentType,
            100,
            "/download",
            DateTimeOffset.UtcNow.AddHours(2),
            5);

        var blobStorage = Substitute.For<IExportBlobStorage>();
        blobStorage
            .OpenReadAsync(tenantId, created.JobId, "missing.xlsx", Arg.Any<CancellationToken>())
            .Returns((Stream?)null);

        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(tenantId);

        // Act
        var result = await DownloadCampaignExportEndpoint.HandleAsync(
            created.JobId,
            queryTenantId: null,
            expires: null,
            signature: null,
            coordinator,
            blobStorage,
            signer,
            tenantContext,
            CancellationToken.None);

        // Assert
        result.Should().BeOfType<NotFound>();
    }

    private static ExportDownloadSigner CreateSigner()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [ExportDownloadSigner.ConfigurationKey] = "test-signing-key-for-analytics-excel-endpoint-tests"
            })
            .Build();
        return new ExportDownloadSigner(config);
    }
}
