using System.Text.Json;
using System.Threading.Channels;

using FluentAssertions;

using InboxHero.ContactManagementApi.Features.Contacts.Export.Start;
using InboxHero.ContactManagementApi.Features.Contacts.Export.Stream;
using InboxHero.ContactManagementApi.Infrastructure.Export;
using InboxHero.ContactManagementApi.Serialization;
using InboxHero.Shared.Exports;
using InboxHero.Shared.TenantContext;

using MediatR;

using Microsoft.AspNetCore.Http.HttpResults;

using NSubstitute;

using Xunit;

namespace InboxHero.ContactManagementApi.Tests.Features.Export;

public sealed class ContactsExportEndpointsTests
{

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
