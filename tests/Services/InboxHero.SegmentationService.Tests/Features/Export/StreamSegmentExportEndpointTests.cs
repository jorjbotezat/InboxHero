using FluentAssertions;

using InboxHero.SegmentationService.Features.Segments.Export.Stream;
using InboxHero.Shared.Exports;
using InboxHero.Shared.TenantContext;

using Microsoft.AspNetCore.Http.HttpResults;

using NSubstitute;

using Xunit;

namespace InboxHero.SegmentationService.Tests.Features.Export;

public sealed class StreamSegmentExportEndpointTests
{
    [Fact]
    public void Handle_UnknownJob_ReturnsNotFound()
    {
        var coordinator = new ExportJobCoordinator();
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(Guid.NewGuid());

        var result = StreamSegmentExportEndpoint.Handle(
            Guid.NewGuid(),
            coordinator,
            tenantContext,
            CancellationToken.None);

        result.Should().BeOfType<NotFound>();
    }

    [Fact]
    public void Handle_JobBelongsToAnotherTenant_ReturnsNotFound()
    {
        var coordinator = new ExportJobCoordinator();
        var ownerTenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        var job = coordinator.CreateJob(ownerTenantId);

        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(otherTenantId);

        var result = StreamSegmentExportEndpoint.Handle(
            job.JobId,
            coordinator,
            tenantContext,
            CancellationToken.None);

        result.Should().BeOfType<NotFound>();
    }

    [Fact]
    public void Handle_ExistingJob_ReturnsServerSentEventsResult()
    {
        var coordinator = new ExportJobCoordinator();
        var tenantId = Guid.NewGuid();
        var job = coordinator.CreateJob(tenantId);

        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(tenantId);

        var result = StreamSegmentExportEndpoint.Handle(
            job.JobId,
            coordinator,
            tenantContext,
            CancellationToken.None);

        result.Should().BeOfType<ServerSentEventsResult<ExportJobSnapshot>>();
    }

    [Fact]
    public async Task StreamSnapshotsAsync_YieldsLifecycleUpdatesUntilCompleted()
    {
        var coordinator = new ExportJobCoordinator();
        var tenantId = Guid.NewGuid();
        var job = coordinator.CreateJob(tenantId, totalRows: 10);

        var snapshots = new List<ExportJobSnapshot>();
        var streamTask = Task.Run(async () =>
        {
            await foreach (var item in StreamSegmentExportEndpoint.StreamSnapshotsAsync(
                coordinator, tenantId, job.JobId, CancellationToken.None))
            {
                snapshots.Add(item);
            }
        });

        // Give subscriber a brief moment to attach, then publish updates
        await Task.Delay(50);
        coordinator.UpdateProgress(tenantId, job.JobId, 5, 10);
        coordinator.MarkCompleted(
            tenantId,
            job.JobId,
            "segment.csv",
            "text/csv; charset=utf-8",
            128,
            "/api/segments/exports/download",
            DateTimeOffset.UtcNow.AddHours(24),
            10);

        await streamTask.WaitAsync(TimeSpan.FromSeconds(5));

        snapshots.Should().Contain(s => s.Status == ExportJobStatus.Queued);
        snapshots.Should().Contain(s => s.Status == ExportJobStatus.Completed && s.ProcessedRows == 10);
    }

    [Fact]
    public async Task StreamSnapshotsAsync_ClientCancellation_CompletesGracefullyWithoutThrowing()
    {
        var coordinator = new ExportJobCoordinator();
        var tenantId = Guid.NewGuid();
        var job = coordinator.CreateJob(tenantId);

        using var cts = new CancellationTokenSource();
        var snapshots = new List<ExportJobSnapshot>();

        await foreach (var item in StreamSegmentExportEndpoint.StreamSnapshotsAsync(
            coordinator, tenantId, job.JobId, cts.Token))
        {
            snapshots.Add(item);
            await cts.CancelAsync();
        }

        snapshots.Should().HaveCount(1);
        snapshots[0].Status.Should().Be(ExportJobStatus.Queued);
    }
}
