using System.Runtime.CompilerServices;
using System.Text.Json;

using FluentAssertions;

using InboxHero.Shared.Exports;

using NSubstitute;

using Xunit;

namespace InboxHero.Shared.Tests.Exports;

public sealed class ExportEndpointHelpersTests
{
    [Fact]
    public async Task StreamSnapshotsAsync_YieldsAllSnapshotsFromCoordinator()
    {
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var queued = CreateSnapshot(jobId, tenantId, ExportJobStatus.Queued);
        var completed = CreateSnapshot(jobId, tenantId, ExportJobStatus.Completed);

        var coordinator = Substitute.For<IExportJobCoordinator>();
        coordinator.SubscribeAsync(tenantId, jobId, Arg.Any<CancellationToken>())
            .Returns(YieldItemsAsync([queued, completed]));

        var received = new List<ExportJobSnapshot>();
        await foreach (var snapshot in ExportEndpointHelpers.StreamSnapshotsAsync(
            coordinator, tenantId, jobId, CancellationToken.None))
        {
            received.Add(snapshot);
        }

        received.Should().Equal(queued, completed);
        ExportEndpointHelpers.ProgressEventType.Should().Be("export-progress");
    }

    [Fact]
    public async Task StreamSnapshotsAsync_WhenCancelled_StopsGracefullyWithoutThrowing()
    {
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        using var cts = new CancellationTokenSource();

        var coordinator = Substitute.For<IExportJobCoordinator>();
        coordinator.SubscribeAsync(tenantId, jobId, Arg.Any<CancellationToken>())
            .Returns(_ => ThrowCancellationAfterFirstAsync(
                CreateSnapshot(jobId, tenantId, ExportJobStatus.Processing),
                cts));

        var received = new List<ExportJobSnapshot>();
        await foreach (var snapshot in ExportEndpointHelpers.StreamSnapshotsAsync(
            coordinator, tenantId, jobId, cts.Token))
        {
            received.Add(snapshot);
        }

        received.Should().ContainSingle(s => s.Status == ExportJobStatus.Processing);
    }

    [Fact]
    public void ExportJobSnapshot_SerializesStatusAsStringWithCamelCaseProperties()
    {
        var snapshot = CreateSnapshot(Guid.NewGuid(), Guid.NewGuid(), ExportJobStatus.Completed);
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        var json = JsonSerializer.Serialize(snapshot, options);

        json.Should().Contain("\"status\":\"Completed\"");
        json.Should().Contain("\"jobId\":");
        json.Should().Contain("\"tenantId\":");
        json.Should().Contain("\"processedRows\":");
    }

    private static ExportJobSnapshot CreateSnapshot(Guid jobId, Guid tenantId, ExportJobStatus status) =>
        new(
            jobId,
            tenantId,
            status,
            ProcessedRows: 10,
            TotalRows: 10,
            FileName: "export.csv",
            ContentType: "text/csv",
            FileSizeBytes: 128,
            ErrorMessage: null,
            CreatedAt: DateTimeOffset.UtcNow,
            CompletedAt: status == ExportJobStatus.Completed ? DateTimeOffset.UtcNow : null,
            ExpiresAt: null,
            DownloadUrl: null);

    private static async IAsyncEnumerable<ExportJobSnapshot> YieldItemsAsync(
        IEnumerable<ExportJobSnapshot> items,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return item;
            await Task.Yield();
        }
    }

    private static async IAsyncEnumerable<ExportJobSnapshot> ThrowCancellationAfterFirstAsync(
        ExportJobSnapshot first,
        CancellationTokenSource cts)
    {
        yield return first;
        await cts.CancelAsync();
        throw new OperationCanceledException(cts.Token);
    }
}
