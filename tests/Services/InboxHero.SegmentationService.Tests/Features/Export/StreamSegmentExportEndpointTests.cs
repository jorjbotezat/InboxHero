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
        var initialReceived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var streamTask = Task.Run(async () =>
        {
            await foreach (var item in StreamSegmentExportEndpoint.StreamSnapshotsAsync(
                coordinator, tenantId, job.JobId, CancellationToken.None))
            {
                snapshots.Add(item);
                if (item.Status == ExportJobStatus.Queued)
                {
                    initialReceived.TrySetResult();
                }
            }
        }, TestContext.Current.CancellationToken);

        await initialReceived.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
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

        await streamTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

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
