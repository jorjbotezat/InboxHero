using FluentAssertions;

using InboxHero.Shared.Exports;

using Microsoft.Extensions.Logging.Abstractions;

using NSubstitute;
using NSubstitute.ExceptionExtensions;

using Xunit;

namespace InboxHero.Shared.Tests.Exports;

public sealed class ExpiredExportCleanupWorkerTests
{
    [Fact]
    public async Task RunCleanupIterationAsync_InvokesBlobStorageAndReturnsDeletedCount()
    {
        var storage = Substitute.For<IExportBlobStorage>();
        storage.DeleteExpiredBlobsAsync(Arg.Any<CancellationToken>()).Returns(3);

        var worker = new ExpiredExportCleanupWorker(storage, NullLogger<ExpiredExportCleanupWorker>.Instance);

        var deleted = await worker.RunCleanupIterationAsync(CancellationToken.None);

        deleted.Should().Be(3);
        await storage.Received(1).DeleteExpiredBlobsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ExecuteAsync_RunsPeriodically_AndSurvivesTransientFailures()
    {
        var storage = Substitute.For<IExportBlobStorage>();
        var callCount = 0;
        var secondCallSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        storage.DeleteExpiredBlobsAsync(Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                var current = Interlocked.Increment(ref callCount);
                if (current == 1)
                {
                    throw new InvalidOperationException("Transient Azurite failure");
                }

                secondCallSignal.TrySetResult();
                return Task.FromResult(1);
            });

        using var worker = new ExpiredExportCleanupWorker(
            storage,
            NullLogger<ExpiredExportCleanupWorker>.Instance,
            interval: TimeSpan.FromMilliseconds(20));

        await worker.StartAsync(CancellationToken.None);
        var completed = await Task.WhenAny(secondCallSignal.Task, Task.Delay(TimeSpan.FromSeconds(5)));
        await worker.StopAsync(CancellationToken.None);

        completed.Should().Be(secondCallSignal.Task);
        callCount.Should().BeGreaterThanOrEqualTo(2);
    }

    [Fact]
    public void Constructor_ThrowsOnNonPositiveInterval()
    {
        var storage = Substitute.For<IExportBlobStorage>();

        var act = () => new ExpiredExportCleanupWorker(
            storage,
            NullLogger<ExpiredExportCleanupWorker>.Instance,
            interval: TimeSpan.Zero);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
