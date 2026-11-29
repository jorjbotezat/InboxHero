using System.Security.Claims;
using System.Text;

using FluentAssertions;
using InboxHero.SegmentationService.Features.Segments.Export.Download;
using InboxHero.SegmentationService.Infrastructure.Exports;
using InboxHero.Shared.Auth;
using InboxHero.Shared.Exports;
using InboxHero.Shared.TenantContext;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Configuration;
using NSubstitute;
using Xunit;

namespace InboxHero.SegmentationService.Tests.Features.Export;

public sealed class DownloadSegmentExportEndpointTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task HandleAsync_ValidSignedUrl_StreamsCsvFile()
    {
        // Arrange
        var timeProvider = new FixedTimeProvider(FixedNow);
        var coordinator = new ExportJobCoordinator(timeProvider);
        var signer = CreateSigner(timeProvider);
        var tenantId = Guid.NewGuid();
        var fileName = "segment-vip-12345678.csv";
        var job = CreateCompletedJob(coordinator, tenantId, fileName, FixedNow.AddHours(24));
        var (expires, sig) = signer.Sign(tenantId, job.JobId, fileName);

        var csvBytes = Encoding.UTF8.GetBytes("Email\r\nalice@example.com\r\n");
        var blobStorage = Substitute.For<IExportBlobStorage>();
        blobStorage.OpenReadAsync(tenantId, job.JobId, fileName, Arg.Any<CancellationToken>())
            .Returns(new MemoryStream(csvBytes));

        var httpContext = new DefaultHttpContext();
        var tenantContext = Substitute.For<ITenantContext>();

        // Act
        var result = await DownloadSegmentExportEndpoint.HandleAsync(
            job.JobId, tenantId, expires, sig, httpContext, tenantContext, coordinator, blobStorage, signer, CancellationToken.None);

        // Assert
        var streamResult = result.Should().BeOfType<FileStreamHttpResult>().Subject;
        streamResult.ContentType.Should().Be(SegmentCsvExportWorker.CsvContentType);
        streamResult.FileDownloadName.Should().Be(fileName);
    }

    [Fact]
    public async Task HandleAsync_InvalidSignature_ReturnsUnauthorized()
    {
        var timeProvider = new FixedTimeProvider(FixedNow);
        var coordinator = new ExportJobCoordinator(timeProvider);
        var signer = CreateSigner(timeProvider);
        var tenantId = Guid.NewGuid();
        var job = CreateCompletedJob(coordinator, tenantId, "segment.csv", FixedNow.AddHours(24));
        var (expires, _) = signer.Sign(tenantId, job.JobId, "segment.csv");

        var result = await DownloadSegmentExportEndpoint.HandleAsync(
            job.JobId,
            tenantId,
            expires,
            "tampered-signature",
            new DefaultHttpContext(),
            Substitute.For<ITenantContext>(),
            coordinator,
            Substitute.For<IExportBlobStorage>(),
            signer,
            CancellationToken.None);

        result.Should().BeOfType<UnauthorizedHttpResult>();
    }

    [Fact]
    public async Task HandleAsync_SignedRequestMissingTenantId_ReturnsUnauthorized()
    {
        var timeProvider = new FixedTimeProvider(FixedNow);
        var coordinator = new ExportJobCoordinator(timeProvider);
        var signer = CreateSigner(timeProvider);

        var result = await DownloadSegmentExportEndpoint.HandleAsync(
            Guid.NewGuid(),
            tenantId: null,
            expires: FixedNow.AddMinutes(10).ToUnixTimeSeconds(),
            sig: "abc",
            new DefaultHttpContext(),
            Substitute.For<ITenantContext>(),
            coordinator,
            Substitute.For<IExportBlobStorage>(),
            signer,
            CancellationToken.None);

        result.Should().BeOfType<UnauthorizedHttpResult>();
    }

    [Fact]
    public async Task HandleAsync_SignedRequestUnknownJob_ReturnsUnauthorized()
    {
        var timeProvider = new FixedTimeProvider(FixedNow);
        var coordinator = new ExportJobCoordinator(timeProvider);
        var signer = CreateSigner(timeProvider);
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var (expires, sig) = signer.Sign(tenantId, jobId, "segment.csv");

        var result = await DownloadSegmentExportEndpoint.HandleAsync(
            jobId,
            tenantId,
            expires,
            sig,
            new DefaultHttpContext(),
            Substitute.For<ITenantContext>(),
            coordinator,
            Substitute.For<IExportBlobStorage>(),
            signer,
            CancellationToken.None);

        result.Should().BeOfType<UnauthorizedHttpResult>();
    }

    [Fact]
    public async Task HandleAsync_AuthenticatedTenantContext_StreamsCsvFile()
    {
        var timeProvider = new FixedTimeProvider(FixedNow);
        var coordinator = new ExportJobCoordinator(timeProvider);
        var signer = CreateSigner(timeProvider);
        var tenantId = Guid.NewGuid();
        var fileName = "segment-auth.csv";
        var job = CreateCompletedJob(coordinator, tenantId, fileName, FixedNow.AddHours(24));

        var blobStorage = Substitute.For<IExportBlobStorage>();
        blobStorage.OpenReadAsync(tenantId, job.JobId, fileName, Arg.Any<CancellationToken>())
            .Returns(new MemoryStream(Encoding.UTF8.GetBytes("Email\r\n")));

        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(tenantId);

        var result = await DownloadSegmentExportEndpoint.HandleAsync(
            job.JobId, null, null, null, new DefaultHttpContext(), tenantContext, coordinator, blobStorage, signer, CancellationToken.None);

        var streamResult = result.Should().BeOfType<FileStreamHttpResult>().Subject;
        streamResult.ContentType.Should().Be(SegmentCsvExportWorker.CsvContentType);
        streamResult.FileDownloadName.Should().Be(fileName);
    }

    [Fact]
    public async Task HandleAsync_AuthenticatedViaGroupClaimWithoutTenantMiddleware_StreamsCsvFile()
    {
        var timeProvider = new FixedTimeProvider(FixedNow);
        var coordinator = new ExportJobCoordinator(timeProvider);
        var signer = CreateSigner(timeProvider);
        var tenantId = Guid.NewGuid();
        var fileName = "segment-claim.csv";
        var job = CreateCompletedJob(coordinator, tenantId, fileName, FixedNow.AddHours(24));

        var blobStorage = Substitute.For<IExportBlobStorage>();
        blobStorage.OpenReadAsync(tenantId, job.JobId, fileName, Arg.Any<CancellationToken>())
            .Returns(new MemoryStream(Encoding.UTF8.GetBytes("Email\r\n")));

        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim("groups", $"/tenants/{tenantId}/{InboxHeroRoles.CampaignManager}")],
                "Bearer"))
        };

        var result = await DownloadSegmentExportEndpoint.HandleAsync(
            job.JobId, null, null, null, httpContext, Substitute.For<ITenantContext>(), coordinator, blobStorage, signer, CancellationToken.None);

        result.Should().BeOfType<FileStreamHttpResult>();
    }

    [Fact]
    public async Task HandleAsync_PlatformAdminWithTenantHeader_StreamsCsvFile()
    {
        var timeProvider = new FixedTimeProvider(FixedNow);
        var coordinator = new ExportJobCoordinator(timeProvider);
        var signer = CreateSigner(timeProvider);
        var tenantId = Guid.NewGuid();
        var fileName = "segment-admin.csv";
        var job = CreateCompletedJob(coordinator, tenantId, fileName, FixedNow.AddHours(24));

        var blobStorage = Substitute.For<IExportBlobStorage>();
        blobStorage.OpenReadAsync(tenantId, job.JobId, fileName, Arg.Any<CancellationToken>())
            .Returns(new MemoryStream(Encoding.UTF8.GetBytes("Email\r\n")));

        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.Role, InboxHeroRoles.PlatformAdmin)],
                "Bearer"))
        };
        httpContext.Request.Headers["X-Tenant-Id"] = tenantId.ToString();

        var result = await DownloadSegmentExportEndpoint.HandleAsync(
            job.JobId, null, null, null, httpContext, Substitute.For<ITenantContext>(), coordinator, blobStorage, signer, CancellationToken.None);

        result.Should().BeOfType<FileStreamHttpResult>();
    }

    [Fact]
    public async Task HandleAsync_UnauthenticatedWithoutSignedParams_ReturnsUnauthorized()
    {
        var timeProvider = new FixedTimeProvider(FixedNow);
        var coordinator = new ExportJobCoordinator(timeProvider);
        var signer = CreateSigner(timeProvider);

        var result = await DownloadSegmentExportEndpoint.HandleAsync(
            Guid.NewGuid(),
            null,
            null,
            null,
            new DefaultHttpContext(),
            Substitute.For<ITenantContext>(),
            coordinator,
            Substitute.For<IExportBlobStorage>(),
            signer,
            CancellationToken.None);

        result.Should().BeOfType<UnauthorizedHttpResult>();
    }

    [Fact]
    public async Task HandleAsync_AuthenticatedUnknownJob_ReturnsNotFound()
    {
        var timeProvider = new FixedTimeProvider(FixedNow);
        var coordinator = new ExportJobCoordinator(timeProvider);
        var signer = CreateSigner(timeProvider);
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(Guid.NewGuid());

        var result = await DownloadSegmentExportEndpoint.HandleAsync(
            Guid.NewGuid(),
            null,
            null,
            null,
            new DefaultHttpContext(),
            tenantContext,
            coordinator,
            Substitute.For<IExportBlobStorage>(),
            signer,
            CancellationToken.None);

        result.Should().BeOfType<NotFound>();
    }

    [Fact]
    public async Task HandleAsync_JobNotCompleted_ReturnsConflict()
    {
        var timeProvider = new FixedTimeProvider(FixedNow);
        var coordinator = new ExportJobCoordinator(timeProvider);
        var signer = CreateSigner(timeProvider);
        var tenantId = Guid.NewGuid();
        var job = coordinator.CreateJob(tenantId);
        coordinator.UpdateProgress(tenantId, job.JobId, 10, 100);

        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(tenantId);

        var result = await DownloadSegmentExportEndpoint.HandleAsync(
            job.JobId,
            null,
            null,
            null,
            new DefaultHttpContext(),
            tenantContext,
            coordinator,
            Substitute.For<IExportBlobStorage>(),
            signer,
            CancellationToken.None);

        result.Should().BeOfType<Conflict>();
    }

    [Fact]
    public async Task HandleAsync_JobExpired_ReturnsGone()
    {
        var timeProvider = new MutableTimeProvider(FixedNow);
        var coordinator = new ExportJobCoordinator(timeProvider);
        var signer = CreateSigner(timeProvider);
        var tenantId = Guid.NewGuid();
        var job = CreateCompletedJob(coordinator, tenantId, "expired.csv", FixedNow.AddMinutes(5));

        timeProvider.Advance(TimeSpan.FromMinutes(10));

        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(tenantId);

        var result = await DownloadSegmentExportEndpoint.HandleAsync(
            job.JobId,
            null,
            null,
            null,
            new DefaultHttpContext(),
            tenantContext,
            coordinator,
            Substitute.For<IExportBlobStorage>(),
            signer,
            CancellationToken.None);

        var statusResult = result.Should().BeOfType<StatusCodeHttpResult>().Subject;
        statusResult.StatusCode.Should().Be(StatusCodes.Status410Gone);
    }

    [Fact]
    public async Task HandleAsync_BlobMissing_ReturnsNotFound()
    {
        var timeProvider = new FixedTimeProvider(FixedNow);
        var coordinator = new ExportJobCoordinator(timeProvider);
        var signer = CreateSigner(timeProvider);
        var tenantId = Guid.NewGuid();
        var fileName = "missing.csv";
        var job = CreateCompletedJob(coordinator, tenantId, fileName, FixedNow.AddHours(24));

        var blobStorage = Substitute.For<IExportBlobStorage>();
        blobStorage.OpenReadAsync(tenantId, job.JobId, fileName, Arg.Any<CancellationToken>())
            .Returns((Stream?)null);

        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(tenantId);

        var result = await DownloadSegmentExportEndpoint.HandleAsync(
            job.JobId,
            null,
            null,
            null,
            new DefaultHttpContext(),
            tenantContext,
            coordinator,
            blobStorage,
            signer,
            CancellationToken.None);

        result.Should().BeOfType<NotFound>();
    }

    private static ExportJobSnapshot CreateCompletedJob(
        ExportJobCoordinator coordinator,
        Guid tenantId,
        string fileName,
        DateTimeOffset expiresAt)
    {
        var job = coordinator.CreateJob(tenantId);
        return coordinator.MarkCompleted(
            tenantId,
            job.JobId,
            fileName,
            SegmentCsvExportWorker.CsvContentType,
            64,
            $"/api/segments/exports/{job.JobId}/download",
            expiresAt,
            1)!;
    }

    private static ExportDownloadSigner CreateSigner(TimeProvider timeProvider)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [ExportDownloadSigner.ConfigurationKey] = "unit-test-signing-secret-material-123456"
            })
            .Build();
        return new ExportDownloadSigner(config, timeProvider);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class MutableTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = utcNow;
        public override DateTimeOffset GetUtcNow() => _utcNow;
        public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
    }
}
