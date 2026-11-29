using System.Text;
using System.Threading.Channels;

using FluentAssertions;
using InboxHero.SegmentationService.Domain;
using InboxHero.SegmentationService.Infrastructure.DbContexts;
using InboxHero.SegmentationService.Infrastructure.Exports;
using InboxHero.Shared.Contracts.Contacts;
using InboxHero.Shared.Exports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace InboxHero.SegmentationService.Tests.Features.Export;

public sealed class SegmentCsvExportWorkerTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ProcessWorkItemAsync_WritesCsvAndMarksCompletedWithSignedDownloadUrl()
    {
        // Arrange
        var dbName = Guid.NewGuid().ToString();
        var tenantId = Guid.NewGuid();
        var segment = new Segment(tenantId, "VIP Customers!", new Criteria("email", "@example.com", CriteriaOperation.Contains));
        await SeedSegmentAsync(dbName, segment);

        var contacts = new List<ContactSearchDocument>
        {
            new()
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                Email = "alice@example.com",
                FirstName = "Alice",
                LastName = "Smith",
                PhoneNumber = "+15551234",
                Company = "Acme, Inc.",
                JobTitle = "CTO",
                CreatedAt = new DateTime(2026, 1, 10, 8, 30, 0, DateTimeKind.Utc),
                LastModifiedAt = new DateTime(2026, 2, 10, 9, 0, 0, DateTimeKind.Utc),
                CustomFields = new ContactCustomFieldsDocument
                {
                    Strings = new Dictionary<string, string> { ["tier"] = "gold" },
                    Numbers = new Dictionary<string, double> { ["score"] = 99.5 },
                    Dates = new Dictionary<string, DateTimeOffset> { ["renewal"] = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero) },
                    Booleans = new Dictionary<string, bool> { ["active"] = true }
                }
            },
            new()
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                Email = "bob@example.com",
                FirstName = "=CMD()",
                CreatedAt = new DateTime(2026, 1, 11, 8, 30, 0, DateTimeKind.Utc),
                CustomFields = new ContactCustomFieldsDocument()
            }
        };

        var searchService = Substitute.For<ISegmentSearchService>();
        searchService.GetContactCountAsync(Arg.Any<Segment>(), Arg.Any<CancellationToken>()).Returns(2L);
        searchService.StreamContactsAsync(Arg.Any<Segment>(), SegmentCsvExportWorker.BatchSize, Arg.Any<CancellationToken>())
            .Returns(contacts.ToAsyncEnumerable());

        var writtenStream = new NonClosingMemoryStream();
        var blobStorage = Substitute.For<IExportBlobStorage>();
        blobStorage.OpenWriteAsync(
                tenantId,
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                SegmentCsvExportWorker.CsvContentType,
                ExportBlobStorage.DefaultRetention,
                Arg.Any<CancellationToken>())
            .Returns(writtenStream);

        var timeProvider = new FixedTimeProvider(FixedNow);
        var coordinator = new ExportJobCoordinator(timeProvider);
        var signer = CreateSigner(timeProvider);
        var job = coordinator.CreateJob(tenantId);

        var worker = CreateWorker(dbName, searchService, coordinator, blobStorage, signer, timeProvider);

        // Act
        await worker.ProcessWorkItemAsync(new SegmentExportWorkItem(job.JobId, tenantId, segment.Id), CancellationToken.None);

        // Assert
        var snapshot = coordinator.GetSnapshot(tenantId, job.JobId);
        snapshot.Should().NotBeNull();
        snapshot.Status.Should().Be(ExportJobStatus.Completed);
        snapshot.ProcessedRows.Should().Be(2);
        snapshot.TotalRows.Should().Be(2);
        snapshot.ContentType.Should().Be(SegmentCsvExportWorker.CsvContentType);
        snapshot.FileName.Should().StartWith("segment-vip-customers-").And.EndWith(".csv");
        snapshot.FileSizeBytes.Should().Be(writtenStream.Length);
        snapshot.ExpiresAt.Should().Be(FixedNow.Add(ExportBlobStorage.DefaultRetention));
        snapshot.DownloadUrl.Should().StartWith($"/api/segments/exports/{job.JobId}/download?tenantId={tenantId}&expires=");

        // Verify signed query parameters
        var query = System.Web.HttpUtility.ParseQueryString(new Uri($"https://localhost{snapshot.DownloadUrl}").Query);
        var expiresUnix = long.Parse(query["expires"]!);
        var sig = query["sig"]!;
        signer.Verify(tenantId, job.JobId, snapshot.FileName, expiresUnix, sig).Should().BeTrue();

        // Verify CSV content (UTF-8 BOM + header + formula neutralization + custom fields)
        var bytes = writtenStream.ToArray();
        bytes[..3].Should().Equal(0xEF, 0xBB, 0xBF);
        var csvText = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        csvText.Should().Contain("Id,Email,FirstName,LastName,PhoneNumber,Company,JobTitle,CreatedAt,LastModifiedAt,CustomFields\r\n");
        csvText.Should().Contain("alice@example.com,Alice,Smith,'+15551234,\"Acme, Inc.\",CTO,");
        csvText.Should().Contain("tier=gold; score=99.5; renewal=2027-01-01T00:00:00.0000000+00:00; active=true");
        csvText.Should().Contain("bob@example.com,'=CMD()");
    }

    [Fact]
    public async Task ProcessWorkItemAsync_OverOneBatch_ReportsIntermediateProgress()
    {
        // Arrange
        var dbName = Guid.NewGuid().ToString();
        var tenantId = Guid.NewGuid();
        var segment = new Segment(tenantId, "Large Segment", new Criteria("email", "@bulk.com", CriteriaOperation.Contains));
        await SeedSegmentAsync(dbName, segment);

        const int totalContacts = 1005;
        var contacts = Enumerable.Range(1, totalContacts)
            .Select(i => new ContactSearchDocument
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                Email = $"user{i}@bulk.com",
                CreatedAt = FixedNow.UtcDateTime
            })
            .ToList();

        var searchService = Substitute.For<ISegmentSearchService>();
        searchService.GetContactCountAsync(Arg.Any<Segment>(), Arg.Any<CancellationToken>()).Returns(totalContacts);
        searchService.StreamContactsAsync(Arg.Any<Segment>(), SegmentCsvExportWorker.BatchSize, Arg.Any<CancellationToken>())
            .Returns(contacts.ToAsyncEnumerable());

        var coordinator = Substitute.For<IExportJobCoordinator>();
        var blobStorage = Substitute.For<IExportBlobStorage>();
        blobStorage.OpenWriteAsync(
                Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns(new NonClosingMemoryStream());

        var timeProvider = new FixedTimeProvider(FixedNow);
        var signer = CreateSigner(timeProvider);
        var jobId = Guid.NewGuid();
        var worker = CreateWorker(dbName, searchService, coordinator, blobStorage, signer, timeProvider);

        // Act
        await worker.ProcessWorkItemAsync(new SegmentExportWorkItem(jobId, tenantId, segment.Id), CancellationToken.None);

        // Assert
        coordinator.Received(1).UpdateProgress(tenantId, jobId, 0, totalContacts);
        coordinator.Received(1).UpdateProgress(tenantId, jobId, 1000, totalContacts);
        coordinator.Received(1).MarkCompleted(
            tenantId,
            jobId,
            Arg.Any<string>(),
            SegmentCsvExportWorker.CsvContentType,
            Arg.Is<long>(size => size > 0),
            Arg.Any<string>(),
            FixedNow.Add(ExportBlobStorage.DefaultRetention),
            totalContacts);
    }

    [Fact]
    public async Task ProcessWorkItemAsync_SegmentNotFound_MarksJobFailed()
    {
        // Arrange
        var dbName = Guid.NewGuid().ToString();
        var tenantId = Guid.NewGuid();
        var missingSegmentId = Guid.NewGuid();

        var searchService = Substitute.For<ISegmentSearchService>();
        var blobStorage = Substitute.For<IExportBlobStorage>();
        var timeProvider = new FixedTimeProvider(FixedNow);
        var coordinator = new ExportJobCoordinator(timeProvider);
        var signer = CreateSigner(timeProvider);
        var job = coordinator.CreateJob(tenantId);

        var worker = CreateWorker(dbName, searchService, coordinator, blobStorage, signer, timeProvider);

        // Act
        await worker.ProcessWorkItemAsync(new SegmentExportWorkItem(job.JobId, tenantId, missingSegmentId), CancellationToken.None);

        // Assert
        var snapshot = coordinator.GetSnapshot(tenantId, job.JobId);
        snapshot!.Status.Should().Be(ExportJobStatus.Failed);
        snapshot.ErrorMessage.Should().Contain(missingSegmentId.ToString());
    }

    [Fact]
    public async Task ProcessWorkItemAsync_SearchThrows_MarksJobFailedWithSanitizedMessage()
    {
        // Arrange
        var dbName = Guid.NewGuid().ToString();
        var tenantId = Guid.NewGuid();
        var segment = new Segment(tenantId, "Broken Segment", new Criteria("email", "@err.com", CriteriaOperation.Contains));
        await SeedSegmentAsync(dbName, segment);

        var searchService = Substitute.For<ISegmentSearchService>();
        searchService.GetContactCountAsync(Arg.Any<Segment>(), Arg.Any<CancellationToken>())
            .Returns<long>(_ => throw new InvalidOperationException("secret es connection details"));

        var blobStorage = Substitute.For<IExportBlobStorage>();
        var timeProvider = new FixedTimeProvider(FixedNow);
        var coordinator = new ExportJobCoordinator(timeProvider);
        var signer = CreateSigner(timeProvider);
        var job = coordinator.CreateJob(tenantId);

        var worker = CreateWorker(dbName, searchService, coordinator, blobStorage, signer, timeProvider);

        // Act
        await worker.ProcessWorkItemAsync(new SegmentExportWorkItem(job.JobId, tenantId, segment.Id), CancellationToken.None);

        // Assert
        var snapshot = coordinator.GetSnapshot(tenantId, job.JobId);
        snapshot!.Status.Should().Be(ExportJobStatus.Failed);
        snapshot.ErrorMessage.Should().Be("Failed to export segment contacts.");
    }

    [Fact]
    public async Task ProcessWorkItemAsync_Cancelled_MarksFailedAndRethrows()
    {
        // Arrange
        var dbName = Guid.NewGuid().ToString();
        var tenantId = Guid.NewGuid();
        var segment = new Segment(tenantId, "Cancel Segment", new Criteria("email", "@cancel.com", CriteriaOperation.Contains));
        await SeedSegmentAsync(dbName, segment);

        using var cts = new CancellationTokenSource();
        var searchService = Substitute.For<ISegmentSearchService>();
        searchService.GetContactCountAsync(Arg.Any<Segment>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                cts.Cancel();
                return Task.FromCanceled<long>(cts.Token);
            });

        var blobStorage = Substitute.For<IExportBlobStorage>();
        var timeProvider = new FixedTimeProvider(FixedNow);
        var coordinator = new ExportJobCoordinator(timeProvider);
        var signer = CreateSigner(timeProvider);
        var job = coordinator.CreateJob(tenantId);

        var worker = CreateWorker(dbName, searchService, coordinator, blobStorage, signer, timeProvider);

        // Act
        var act = () => worker.ProcessWorkItemAsync(new SegmentExportWorkItem(job.JobId, tenantId, segment.Id), cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        var snapshot = coordinator.GetSnapshot(tenantId, job.JobId);
        snapshot!.Status.Should().Be(ExportJobStatus.Failed);
        snapshot.ErrorMessage.Should().Be("Export was cancelled.");
    }

    [Fact]
    public async Task ExecuteAsync_ProcessesChannelItemAndStopsGracefully()
    {
        // Arrange
        var dbName = Guid.NewGuid().ToString();
        var tenantId = Guid.NewGuid();
        var segment = new Segment(tenantId, "Hosted Segment", new Criteria("email", "@host.com", CriteriaOperation.Contains));
        await SeedSegmentAsync(dbName, segment);

        var searchService = Substitute.For<ISegmentSearchService>();
        searchService.GetContactCountAsync(Arg.Any<Segment>(), Arg.Any<CancellationToken>()).Returns(0L);
        searchService.StreamContactsAsync(Arg.Any<Segment>(), SegmentCsvExportWorker.BatchSize, Arg.Any<CancellationToken>())
            .Returns(Array.Empty<ContactSearchDocument>().ToAsyncEnumerable());

        var blobStorage = Substitute.For<IExportBlobStorage>();
        blobStorage.OpenWriteAsync(
                Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<TimeSpan?>(), Arg.Any<CancellationToken>())
            .Returns(new NonClosingMemoryStream());

        var timeProvider = new FixedTimeProvider(FixedNow);
        var coordinator = new ExportJobCoordinator(timeProvider);
        var signer = CreateSigner(timeProvider);
        var channel = Channel.CreateBounded<SegmentExportWorkItem>(10);
        var job = coordinator.CreateJob(tenantId);

        var worker = CreateWorker(dbName, searchService, coordinator, blobStorage, signer, timeProvider, channel);

        // Act
        await worker.StartAsync(CancellationToken.None);
        await channel.Writer.WriteAsync(new SegmentExportWorkItem(job.JobId, tenantId, segment.Id));
        channel.Writer.Complete();

        var completed = await WaitForTerminalAsync(coordinator, tenantId, job.JobId);
        await worker.StopAsync(CancellationToken.None);

        // Assert
        completed.Should().NotBeNull();
        completed.Status.Should().Be(ExportJobStatus.Completed);
        completed.ProcessedRows.Should().Be(0);
    }

    [Theory]
    [InlineData("VIP Contacts 2026!", "segment-vip-contacts-2026-")]
    [InlineData("   ", "segment-")]
    [InlineData("!!!###", "segment-")]
    [InlineData("A very long segment name that definitely exceeds the forty eight character slug cap", "segment-a-very-long-segment-name-that-definitely-exceeds-")]
    public void BuildFileName_SanitizesSlugAndAppendsShortSegmentId(string segmentName, string expectedPrefix)
    {
        var segmentId = Guid.Parse("12345678-90ab-cdef-1234-567890abcdef");

        var fileName = SegmentCsvExportWorker.BuildFileName(segmentName, segmentId);

        fileName.Should().StartWith(expectedPrefix);
        fileName.Should().EndWith("12345678.csv");
        fileName.Should().NotContain("/");
        fileName.Should().NotContain("\\");
        fileName.Should().NotContain("..");
    }

    [Fact]
    public void ByteCountingStream_TracksBytesAcrossSyncWrites()
    {
        using var inner = new MemoryStream();
        using var counting = new ByteCountingStream(inner);

        counting.CanRead.Should().BeFalse();
        counting.CanSeek.Should().BeFalse();
        counting.CanWrite.Should().BeTrue();

        counting.Write([1, 2, 3], 0, 3);
        counting.Write(new ReadOnlySpan<byte>([4, 5]));
        counting.Flush();

        counting.BytesWritten.Should().Be(5);
        counting.Length.Should().Be(5);
        counting.Position.Should().Be(5);
        inner.ToArray().Should().Equal(1, 2, 3, 4, 5);

        var setPos = () => counting.Position = 0;
        var read = () => counting.Read(new byte[1], 0, 1);
        var seek = () => counting.Seek(0, SeekOrigin.Begin);
        var setLen = () => counting.SetLength(0);

        setPos.Should().Throw<NotSupportedException>();
        read.Should().Throw<NotSupportedException>();
        seek.Should().Throw<NotSupportedException>();
        setLen.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public async Task ByteCountingStream_TracksBytesAcrossAsyncWrites()
    {
        using var inner = new MemoryStream();
        await using var counting = new ByteCountingStream(inner);

        await counting.WriteAsync([6, 7, 8, 9], 1, 2, CancellationToken.None);
        await counting.WriteAsync(new ReadOnlyMemory<byte>([10]), CancellationToken.None);
        await counting.FlushAsync(CancellationToken.None);

        counting.BytesWritten.Should().Be(3);
        inner.ToArray().Should().Equal(7, 8, 10);
    }

    private static async Task SeedSegmentAsync(string dbName, Segment segment)
    {
        var options = new DbContextOptionsBuilder<SegmentationServiceDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;
        await using var db = new SegmentationServiceDbContext(options);
        db.Segments.Add(segment);
        await db.SaveChangesAsync();
    }

    private static SegmentCsvExportWorker CreateWorker(
        string dbName,
        ISegmentSearchService searchService,
        IExportJobCoordinator coordinator,
        IExportBlobStorage blobStorage,
        ExportDownloadSigner signer,
        TimeProvider timeProvider,
        Channel<SegmentExportWorkItem>? channel = null)
    {
        var services = new ServiceCollection();
        services.AddDbContext<SegmentationServiceDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddScoped(_ => searchService);
        var provider = services.BuildServiceProvider();

        return new SegmentCsvExportWorker(
            channel ?? Channel.CreateBounded<SegmentExportWorkItem>(10),
            provider.GetRequiredService<IServiceScopeFactory>(),
            coordinator,
            blobStorage,
            signer,
            timeProvider,
            NullLogger<SegmentCsvExportWorker>.Instance);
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

    private static async Task<ExportJobSnapshot?> WaitForTerminalAsync(
        IExportJobCoordinator coordinator,
        Guid tenantId,
        Guid jobId)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        ExportJobSnapshot? last = null;
        await foreach (var snapshot in coordinator.SubscribeAsync(tenantId, jobId, cts.Token))
        {
            last = snapshot;
        }

        return last;
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class NonClosingMemoryStream : MemoryStream
    {
        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
        protected override void Dispose(bool disposing)
        {
            // Keep buffer readable after worker disposes stream
        }
    }
}
