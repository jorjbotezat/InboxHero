using System.Text;
using System.Text.Json;
using System.Threading.Channels;

using FluentAssertions;
using InboxHero.ContactManagementApi.Features.Contacts.Export.Download;
using InboxHero.ContactManagementApi.Features.Contacts.Export.Start;
using InboxHero.ContactManagementApi.Features.Contacts.Export.Stream;
using InboxHero.ContactManagementApi.Infrastructure.Export;
using InboxHero.ContactManagementApi.Serialization;
using InboxHero.Shared.Exports;
using InboxHero.Shared.TenantContext;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Configuration;
using NSubstitute;
using Xunit;

namespace InboxHero.ContactManagementApi.Tests.Features.Export;

public sealed class ContactsExportEndpointsTests
{
    private static ExportDownloadSigner CreateSigner()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [ExportDownloadSigner.ConfigurationKey] = "unit-test-export-signing-secret-key-32bytes"
            })
            .Build();
        return new ExportDownloadSigner(config);
    }

    [Fact]
    public async Task StartCommandHandler_CreatesJobAndEnqueuesWorkItem()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var coordinator = new ExportJobCoordinator();
        var channel = Channel.CreateBounded<ContactsExportWorkItem>(16);
        var handler = new StartContactsExportCommandHandler(coordinator, channel.Writer);

        // Act
        var response = await handler.Handle(new StartContactsExportCommand(tenantId), CancellationToken.None);

        // Assert
        response.JobId.Should().NotBeEmpty();

        var snapshot = coordinator.GetSnapshot(tenantId, response.JobId);
        snapshot.Should().NotBeNull();
        snapshot.Status.Should().Be(ExportJobStatus.Queued);
        snapshot.TenantId.Should().Be(tenantId);

        channel.Reader.TryRead(out var workItem).Should().BeTrue();
        workItem.Should().Be(new ContactsExportWorkItem(tenantId, response.JobId));
    }

    [Fact]
    public async Task StartEndpoint_HandleAsync_ReturnsAcceptedWithStreamLocation()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Is<StartContactsExportCommand>(c => c.TenantId == tenantId), Arg.Any<CancellationToken>())
            .Returns(new StartContactsExportResponse(jobId));

        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(tenantId);

        // Act
        var result = await StartContactsExportEndpoint.HandleAsync(sender, tenantContext, CancellationToken.None);

        // Assert
        result.Should().BeOfType<Accepted<StartContactsExportResponse>>();
        result.Location.Should().Be($"/api/contacts/exports/{jobId}/stream");
        result.Value.Should().Be(new StartContactsExportResponse(jobId));
    }

    [Fact]
    public async Task StreamEndpoint_StreamsSnapshotsUntilCompleted()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var coordinator = new ExportJobCoordinator();
        var created = coordinator.CreateJob(tenantId);

        var received = new List<ExportJobSnapshot>();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        var streamTask = Task.Run(async () =>
        {
            await foreach (var snapshot in StreamContactsExportEndpoint.StreamAsync(
                created.JobId,
                coordinator,
                tenantId,
                cts.Token))
            {
                received.Add(snapshot);
            }
        }, cts.Token);

        await Task.Delay(50, cts.Token);
        coordinator.UpdateProgress(tenantId, created.JobId, 250, 500);
        coordinator.MarkCompleted(
            tenantId,
            created.JobId,
            "contacts.csv",
            ContactsCsvExportWorker.CsvContentType,
            1024,
            "/api/contacts/exports/download",
            DateTimeOffset.UtcNow.AddHours(24),
            500);

        await streamTask;

        // Assert
        received.Should().NotBeEmpty();
        received[^1].Status.Should().Be(ExportJobStatus.Completed);
        received[^1].ProcessedRows.Should().Be(500);
    }

    [Fact]
    public async Task StreamEndpoint_Handle_ReturnsServerSentEventsResult()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var coordinator = new ExportJobCoordinator();
        var created = coordinator.CreateJob(tenantId);

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act
        var result = StreamContactsExportEndpoint.Handle(created.JobId, coordinator, tenantId, cts.Token);

        // Assert
        result.Should().NotBeNull();
    }

    [Fact]
    public async Task StreamEndpoint_WhenCancelled_CompletesGracefullyWithoutThrowing()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var coordinator = new ExportJobCoordinator();
        var created = coordinator.CreateJob(tenantId);
        using var cts = new CancellationTokenSource();

        var received = new List<ExportJobSnapshot>();

        // Act
        await foreach (var snapshot in StreamContactsExportEndpoint.StreamAsync(
            created.JobId,
            coordinator,
            tenantId,
            cts.Token))
        {
            received.Add(snapshot);
            await cts.CancelAsync();
        }

        // Assert
        received.Should().ContainSingle(s => s.Status == ExportJobStatus.Queued);
    }

    [Fact]
    public async Task DownloadEndpoint_WithValidSignedQuery_StreamsCsvFile()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var coordinator = new ExportJobCoordinator();
        var signer = CreateSigner();
        var blobStorage = Substitute.For<IExportBlobStorage>();
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(Guid.Empty);

        var job = coordinator.CreateJob(tenantId);
        const string fileName = "contacts-export-20261129.csv";
        var (expires, sig) = signer.Sign(tenantId, job.JobId, fileName);
        coordinator.MarkCompleted(
            tenantId,
            job.JobId,
            fileName,
            ContactsCsvExportWorker.CsvContentType,
            42,
            "/download",
            DateTimeOffset.UtcNow.AddHours(24),
            1);

        var csvBytes = Encoding.UTF8.GetBytes("Email\r\nuser@example.com\r\n");
        blobStorage.OpenReadAsync(tenantId, job.JobId, fileName, Arg.Any<CancellationToken>())
            .Returns(new MemoryStream(csvBytes));

        // Act
        var result = await DownloadContactsExportEndpoint.HandleAsync(
            job.JobId,
            tenantId,
            expires,
            sig,
            coordinator,
            blobStorage,
            signer,
            tenantContext,
            CancellationToken.None);

        // Assert
        var fileResult = result.Result.Should().BeOfType<FileStreamHttpResult>().Subject;
        fileResult.ContentType.Should().Be(ContactsCsvExportWorker.CsvContentType);
        fileResult.FileDownloadName.Should().Be(fileName);
        await fileResult.FileStream.DisposeAsync();
    }

    [Fact]
    public async Task DownloadEndpoint_WithInvalidSignature_ReturnsUnauthorized()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var coordinator = new ExportJobCoordinator();
        var signer = CreateSigner();
        var blobStorage = Substitute.For<IExportBlobStorage>();
        var tenantContext = Substitute.For<ITenantContext>();

        var job = coordinator.CreateJob(tenantId);
        const string fileName = "contacts.csv";
        var (expires, _) = signer.Sign(tenantId, job.JobId, fileName);
        coordinator.MarkCompleted(
            tenantId,
            job.JobId,
            fileName,
            ContactsCsvExportWorker.CsvContentType,
            10,
            "/download",
            DateTimeOffset.UtcNow.AddHours(24),
            1);

        // Act
        var result = await DownloadContactsExportEndpoint.HandleAsync(
            job.JobId,
            tenantId,
            expires,
            "tampered-signature",
            coordinator,
            blobStorage,
            signer,
            tenantContext,
            CancellationToken.None);

        // Assert
        result.Result.Should().BeOfType<UnauthorizedHttpResult>();
    }

    [Fact]
    public async Task DownloadEndpoint_WithPartialSignedParams_ReturnsUnauthorized()
    {
        // Arrange
        var coordinator = new ExportJobCoordinator();
        var signer = CreateSigner();
        var blobStorage = Substitute.For<IExportBlobStorage>();
        var tenantContext = Substitute.For<ITenantContext>();

        // Act
        var result = await DownloadContactsExportEndpoint.HandleAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            expires: null,
            sig: null,
            coordinator,
            blobStorage,
            signer,
            tenantContext,
            CancellationToken.None);

        // Assert
        result.Result.Should().BeOfType<UnauthorizedHttpResult>();
    }

    [Fact]
    public async Task DownloadEndpoint_WithAuthenticatedTenantContext_StreamsCsvFile()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var coordinator = new ExportJobCoordinator();
        var signer = CreateSigner();
        var blobStorage = Substitute.For<IExportBlobStorage>();
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(tenantId);

        var job = coordinator.CreateJob(tenantId);
        const string fileName = "contacts-auth.csv";
        coordinator.MarkCompleted(
            tenantId,
            job.JobId,
            fileName,
            ContactsCsvExportWorker.CsvContentType,
            20,
            "/download",
            DateTimeOffset.UtcNow.AddHours(24),
            1);

        blobStorage.OpenReadAsync(tenantId, job.JobId, fileName, Arg.Any<CancellationToken>())
            .Returns(new MemoryStream(Encoding.UTF8.GetBytes("Email\r\n")));

        // Act
        var result = await DownloadContactsExportEndpoint.HandleAsync(
            job.JobId,
            tenantId: null,
            expires: null,
            sig: null,
            coordinator,
            blobStorage,
            signer,
            tenantContext,
            CancellationToken.None);

        // Assert
        var fileResult = result.Result.Should().BeOfType<FileStreamHttpResult>().Subject;
        fileResult.FileDownloadName.Should().Be(fileName);
        await fileResult.FileStream.DisposeAsync();
    }

    [Fact]
    public async Task DownloadEndpoint_WhenUnauthenticatedAndUnsigned_ReturnsUnauthorized()
    {
        // Arrange
        var coordinator = new ExportJobCoordinator();
        var signer = CreateSigner();
        var blobStorage = Substitute.For<IExportBlobStorage>();
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(Guid.Empty);

        // Act
        var result = await DownloadContactsExportEndpoint.HandleAsync(
            Guid.NewGuid(),
            tenantId: null,
            expires: null,
            sig: null,
            coordinator,
            blobStorage,
            signer,
            tenantContext,
            CancellationToken.None);

        // Assert
        result.Result.Should().BeOfType<UnauthorizedHttpResult>();
    }

    [Fact]
    public async Task DownloadEndpoint_WhenJobNotCompletedOrMissingBlob_ReturnsNotFound()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var coordinator = new ExportJobCoordinator();
        var signer = CreateSigner();
        var blobStorage = Substitute.For<IExportBlobStorage>();
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(tenantId);

        var queuedJob = coordinator.CreateJob(tenantId);
        var completedJob = coordinator.CreateJob(tenantId);
        coordinator.MarkCompleted(
            tenantId,
            completedJob.JobId,
            "missing.csv",
            ContactsCsvExportWorker.CsvContentType,
            10,
            "/download",
            DateTimeOffset.UtcNow.AddHours(24),
            0);

        blobStorage.OpenReadAsync(tenantId, completedJob.JobId, "missing.csv", Arg.Any<CancellationToken>())
            .Returns((Stream?)null);

        // Act
        var queuedResult = await DownloadContactsExportEndpoint.HandleAsync(
            queuedJob.JobId, null, null, null, coordinator, blobStorage, signer, tenantContext, CancellationToken.None);
        var missingBlobResult = await DownloadContactsExportEndpoint.HandleAsync(
            completedJob.JobId, null, null, null, coordinator, blobStorage, signer, tenantContext, CancellationToken.None);

        // Assert
        queuedResult.Result.Should().BeOfType<NotFound>();
        missingBlobResult.Result.Should().BeOfType<NotFound>();
    }

    [Fact]
    public void ContactManagementJsonContext_RoundTripsExportModels()
    {
        // Arrange
        var response = new StartContactsExportResponse(Guid.NewGuid());
        var snapshot = new ExportJobSnapshot(
            JobId: response.JobId,
            TenantId: Guid.NewGuid(),
            Status: ExportJobStatus.Completed,
            ProcessedRows: 1200,
            TotalRows: 1200,
            FileName: "contacts.csv",
            ContentType: ContactsCsvExportWorker.CsvContentType,
            FileSizeBytes: 65536,
            ErrorMessage: null,
            CreatedAt: DateTimeOffset.UtcNow,
            CompletedAt: DateTimeOffset.UtcNow,
            ExpiresAt: DateTimeOffset.UtcNow.AddHours(24),
            DownloadUrl: "/api/contacts/exports/test/download");

        // Act
        var responseJson = JsonSerializer.Serialize(response, ContactManagementJsonContext.Default.StartContactsExportResponse);
        var roundTrippedResponse = JsonSerializer.Deserialize(responseJson, ContactManagementJsonContext.Default.StartContactsExportResponse);

        var snapshotJson = JsonSerializer.Serialize(snapshot, ContactManagementJsonContext.Default.ExportJobSnapshot);
        var roundTrippedSnapshot = JsonSerializer.Deserialize(snapshotJson, ContactManagementJsonContext.Default.ExportJobSnapshot);

        // Assert
        roundTrippedResponse.Should().Be(response);
        roundTrippedSnapshot.Should().Be(snapshot);
    }
}
