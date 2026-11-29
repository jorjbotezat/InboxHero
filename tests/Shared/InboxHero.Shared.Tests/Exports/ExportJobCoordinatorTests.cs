using FluentAssertions;

using InboxHero.Shared.Exports;

using Xunit;

namespace InboxHero.Shared.Tests.Exports;

public sealed class ExportJobCoordinatorTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Lifecycle_TransitionsFromQueuedToProcessingToCompletedAndExpired()
    {
        var clock = new TestTimeProvider(BaseTime);
        var coordinator = new ExportJobCoordinator(clock);
        var tenantId = Guid.NewGuid();

        var created = coordinator.CreateJob(tenantId, totalRows: 100);
        created.Status.Should().Be(ExportJobStatus.Queued);
        created.TotalRows.Should().Be(100);
        created.CreatedAt.Should().Be(BaseTime);

        var progress = coordinator.UpdateProgress(tenantId, created.JobId, processedRows: 45);
        progress.Should().NotBeNull();
        progress.Status.Should().Be(ExportJobStatus.Processing);
        progress.ProcessedRows.Should().Be(45);
        progress.TotalRows.Should().Be(100);

        clock.Advance(TimeSpan.FromSeconds(10));
        var expiresAt = clock.GetUtcNow().AddHours(24);
        var completed = coordinator.MarkCompleted(
            tenantId,
            created.JobId,
            "contacts.csv",
            "text/csv",
            2048,
            "/api/contacts/exports/1/download?sig=abc",
            expiresAt,
            processedRows: 100);

        completed.Should().NotBeNull();
        completed.Status.Should().Be(ExportJobStatus.Completed);
        completed.FileName.Should().Be("contacts.csv");
        completed.FileSizeBytes.Should().Be(2048);
        completed.CompletedAt.Should().Be(BaseTime.AddSeconds(10));

        // Tenant isolation: another tenant cannot see this job.
        coordinator.GetSnapshot(Guid.NewGuid(), created.JobId).Should().BeNull();

        clock.Advance(TimeSpan.FromHours(24));
        var expired = coordinator.GetSnapshot(tenantId, created.JobId);
        expired.Should().NotBeNull();
        expired.Status.Should().Be(ExportJobStatus.Expired);
    }

    [Fact]
    public void MarkFailed_SetsErrorAndCompletedAt()
    {
        var clock = new TestTimeProvider(BaseTime);
        var coordinator = new ExportJobCoordinator(clock);
        var tenantId = Guid.NewGuid();
        var job = coordinator.CreateJob(tenantId);

        var failed = coordinator.MarkFailed(tenantId, job.JobId, "Blob storage unreachable");

        failed.Should().NotBeNull();
        failed.Status.Should().Be(ExportJobStatus.Failed);
        failed.ErrorMessage.Should().Be("Blob storage unreachable");
        failed.CompletedAt.Should().Be(BaseTime);
    }

    [Fact]
    public void UnknownJob_ReturnsNullOnUpdates()
    {
        var coordinator = new ExportJobCoordinator();
        var tenantId = Guid.NewGuid();
        var missingJobId = Guid.NewGuid();

        coordinator.UpdateProgress(tenantId, missingJobId, 10).Should().BeNull();
        coordinator.MarkFailed(tenantId, missingJobId, "err").Should().BeNull();
        coordinator.MarkCompleted(tenantId, missingJobId, "a.csv", "text/csv", 1, "/d", BaseTime).Should().BeNull();
    }

    [Fact]
    public async Task SubscribeAsync_StreamsInitialAndUpdatesUntilTerminal()
    {
        var clock = new TestTimeProvider(BaseTime);
        var coordinator = new ExportJobCoordinator(clock);
        var tenantId = Guid.NewGuid();
        var job = coordinator.CreateJob(tenantId, totalRows: 50);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var received = new List<ExportJobStatus>();

        var stream = coordinator.SubscribeAsync(tenantId, job.JobId, cts.Token);
        var readTask = Task.Run(async () =>
        {
            await foreach (var snap in stream.WithCancellation(cts.Token))
            {
                received.Add(snap.Status);
            }
        }, cts.Token);

        coordinator.UpdateProgress(tenantId, job.JobId, 25);
        coordinator.MarkCompleted(tenantId, job.JobId, "a.csv", "text/csv", 10, "/dl", BaseTime.AddHours(1), 50);

        await readTask;

        received.Should().Equal(ExportJobStatus.Queued, ExportJobStatus.Processing, ExportJobStatus.Completed);
    }

    [Fact]
    public async Task SubscribeAsync_StopsImmediately_WhenAlreadyTerminal()
    {
        var coordinator = new ExportJobCoordinator();
        var tenantId = Guid.NewGuid();
        var job = coordinator.CreateJob(tenantId);
        coordinator.MarkFailed(tenantId, job.JobId, "boom");

        var received = new List<ExportJobSnapshot>();
        await foreach (var snap in coordinator.SubscribeAsync(tenantId, job.JobId, CancellationToken.None))
        {
            received.Add(snap);
        }

        received.Should().ContainSingle();
        received[0].Status.Should().Be(ExportJobStatus.Failed);
    }

    [Fact]
    public void CreateJob_ThrowsOnEmptyIds()
    {
        var coordinator = new ExportJobCoordinator();

        var emptyTenant = () => coordinator.CreateJob(Guid.Empty);
        var emptyJob = () => coordinator.CreateJob(Guid.NewGuid(), jobId: Guid.Empty);

        emptyTenant.Should().Throw<ArgumentException>();
        emptyJob.Should().Throw<ArgumentException>();
    }
}
