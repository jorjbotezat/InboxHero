using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;

using FluentAssertions;
using InboxHero.ContactManagementApi.Domain.ContactSchemaAggregate;
using InboxHero.ContactManagementApi.Infrastructure.DbContexts;
using InboxHero.ContactManagementApi.Infrastructure.Export;
using InboxHero.Shared.Contracts.Contacts;
using InboxHero.Shared.Exports;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace InboxHero.ContactManagementApi.Tests.Features.Export;

public sealed class ContactsCsvExportWorkerTests : IDisposable
{
    private readonly ServiceProvider _serviceProvider;
    private readonly string _databaseName = Guid.NewGuid().ToString();

    public ContactsCsvExportWorkerTests()
    {
        var services = new ServiceCollection();
        services.AddDbContext<ContactManagementDbContext>(options =>
            options.UseInMemoryDatabase(_databaseName));
        _serviceProvider = services.BuildServiceProvider();
    }

    public void Dispose()
    {
        _serviceProvider.Dispose();
    }

    [Fact]
    public async Task ProcessJobAsync_StreamsContactsWithSortedCustomFieldsAndSignedDownloadUrl()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        await SeedSchemaAsync(tenantId,
        [
            new CustomFieldDefinition("tier", "Tier", ContactFieldType.String),
            new CustomFieldDefinition("active", "Active", ContactFieldType.Boolean),
            new CustomFieldDefinition("score", "Score", ContactFieldType.Number),
            new CustomFieldDefinition("joined_on", "Joined On", ContactFieldType.Date)
        ]);

        var createdAt = new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc);
        var joinedOn = new DateTimeOffset(2026, 10, 15, 0, 0, 0, TimeSpan.Zero);

        var batch1 = new List<ContactSearchDocument>
        {
            new()
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                Email = "alice@example.com",
                FirstName = "Alice",
                LastName = "Smith",
                PhoneNumber = "+15551234",
                Company = "=SUM(A1:A2)",
                JobTitle = "VP, Engineering",
                CreatedAt = createdAt,
                LastModifiedAt = createdAt.AddHours(2),
                CustomFields = new ContactCustomFieldsDocument
                {
                    Strings = new() { ["tier"] = "Enterprise" },
                    Numbers = new() { ["score"] = 98.5 },
                    Dates = new() { ["joined_on"] = joinedOn },
                    Booleans = new() { ["active"] = true }
                }
            }
        };

        var batch2 = new List<ContactSearchDocument>
        {
            new()
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                Email = "bob@example.com",
                FirstName = "Bob",
                CreatedAt = createdAt,
                CustomFields = new ContactCustomFieldsDocument
                {
                    Booleans = new() { ["active"] = false }
                }
            }
        };

        var reader = Substitute.For<IContactsExportReader>();
        reader.CountContactsAsync(tenantId, Arg.Any<CancellationToken>()).Returns(2L);
        reader.StreamContactBatchesAsync(tenantId, ContactsCsvExportWorker.BatchSize, Arg.Any<CancellationToken>())
            .Returns(ToAsyncEnumerable([batch1, batch2]));

        var capturedBytes = new MemoryStream();
        var nonDisposingStream = new NonDisposingMemoryStream(capturedBytes);
        var blobStorage = Substitute.For<IExportBlobStorage>();
        blobStorage.OpenWriteAsync(
                tenantId,
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                ContactsCsvExportWorker.CsvContentType,
                ExportBlobStorage.DefaultRetention,
                Arg.Any<CancellationToken>())
            .Returns(nonDisposingStream);

        var coordinator = new ExportJobCoordinator();
        var signer = CreateSigner();
        var channel = Channel.CreateBounded<ContactsExportWorkItem>(8);
        var worker = new ContactsCsvExportWorker(
            channel.Reader,
            _serviceProvider.GetRequiredService<IServiceScopeFactory>(),
            reader,
            blobStorage,
            coordinator,
            signer,
            NullLogger<ContactsCsvExportWorker>.Instance);

        var job = coordinator.CreateJob(tenantId);

        // Act
        await worker.ProcessJobAsync(new ContactsExportWorkItem(tenantId, job.JobId), CancellationToken.None);

        // Assert
        var snapshot = coordinator.GetSnapshot(tenantId, job.JobId);
        snapshot.Should().NotBeNull();
        snapshot.Status.Should().Be(ExportJobStatus.Completed);
        snapshot.ProcessedRows.Should().Be(2);
        snapshot.TotalRows.Should().Be(2);
        snapshot.ContentType.Should().Be(ContactsCsvExportWorker.CsvContentType);
        snapshot.FileName.Should().EndWith(".csv");
        snapshot.FileSizeBytes.Should().Be(capturedBytes.Length);
        snapshot.DownloadUrl.Should().StartWith($"/api/contacts/exports/{job.JobId}/download?");

        // Verify signed download URL parameters
        var queryPart = snapshot.DownloadUrl.Split('?')[1];
        var parsedQuery = QueryHelpers.ParseQuery(queryPart);
        parsedQuery["tenantId"].ToString().Should().Be(tenantId.ToString());
        var expiresUnix = long.Parse(parsedQuery["expires"].ToString(), CultureInfo.InvariantCulture);
        var sig = parsedQuery["sig"].ToString();
        signer.Verify(tenantId, job.JobId, snapshot.FileName, expiresUnix, sig).Should().BeTrue();

        // Verify UTF-8 BOM and CSV contents (sorted custom columns: active, joined_on, score, tier)
        var rawBytes = capturedBytes.ToArray();
        rawBytes.Take(3).Should().Equal(0xEF, 0xBB, 0xBF);
        var csvText = Encoding.UTF8.GetString(rawBytes, 3, rawBytes.Length - 3);
        var lines = csvText.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        lines.Should().HaveCount(3);
        lines[0].Should().Be("Email,FirstName,LastName,PhoneNumber,Company,JobTitle,CreatedAt,LastModifiedAt,active,joined_on,score,tier");
        lines[1].Should().Contain("alice@example.com,Alice,Smith,'+15551234,'=SUM(A1:A2),\"VP, Engineering\",");
        lines[1].Should().EndWith($",true,{joinedOn.ToString("O", CultureInfo.InvariantCulture)},98.5,Enterprise");
        lines[2].Should().StartWith("bob@example.com,Bob,");
        lines[2].Should().EndWith(",false,,,");
    }

    [Fact]
    public async Task ProcessJobAsync_WithoutSchemaAndNoContacts_WritesHeaderOnlyCsv()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var reader = Substitute.For<IContactsExportReader>();
        reader.CountContactsAsync(tenantId, Arg.Any<CancellationToken>()).Returns(0L);
        reader.StreamContactBatchesAsync(tenantId, ContactsCsvExportWorker.BatchSize, Arg.Any<CancellationToken>())
            .Returns(ToAsyncEnumerable([]));

        var capturedBytes = new MemoryStream();
        var blobStorage = Substitute.For<IExportBlobStorage>();
        blobStorage.OpenWriteAsync(
                tenantId,
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                ContactsCsvExportWorker.CsvContentType,
                ExportBlobStorage.DefaultRetention,
                Arg.Any<CancellationToken>())
            .Returns(new NonDisposingMemoryStream(capturedBytes));

        var coordinator = new ExportJobCoordinator();
        var signer = CreateSigner();
        var channel = Channel.CreateBounded<ContactsExportWorkItem>(8);
        var worker = new ContactsCsvExportWorker(
            channel.Reader,
            _serviceProvider.GetRequiredService<IServiceScopeFactory>(),
            reader,
            blobStorage,
            coordinator,
            signer,
            NullLogger<ContactsCsvExportWorker>.Instance);

        var job = coordinator.CreateJob(tenantId);

        // Act
        await worker.ProcessJobAsync(new ContactsExportWorkItem(tenantId, job.JobId), CancellationToken.None);

        // Assert
        var snapshot = coordinator.GetSnapshot(tenantId, job.JobId);
        snapshot!.Status.Should().Be(ExportJobStatus.Completed);
        snapshot.ProcessedRows.Should().Be(0);

        var rawBytes = capturedBytes.ToArray();
        var csvText = Encoding.UTF8.GetString(rawBytes, 3, rawBytes.Length - 3);
        csvText.Should().Be("Email,FirstName,LastName,PhoneNumber,Company,JobTitle,CreatedAt,LastModifiedAt\r\n");
    }

    [Fact]
    public async Task ProcessJobAsync_WhenReaderThrows_MarksJobFailed()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var reader = Substitute.For<IContactsExportReader>();
        reader.CountContactsAsync(tenantId, Arg.Any<CancellationToken>())
            .Returns<Task<long?>>(_ => throw new InvalidOperationException("Elasticsearch unavailable"));

        var blobStorage = Substitute.For<IExportBlobStorage>();
        var coordinator = new ExportJobCoordinator();
        var channel = Channel.CreateBounded<ContactsExportWorkItem>(8);
        var worker = new ContactsCsvExportWorker(
            channel.Reader,
            _serviceProvider.GetRequiredService<IServiceScopeFactory>(),
            reader,
            blobStorage,
            coordinator,
            CreateSigner(),
            NullLogger<ContactsCsvExportWorker>.Instance);

        var job = coordinator.CreateJob(tenantId);

        // Act
        await worker.ProcessJobAsync(new ContactsExportWorkItem(tenantId, job.JobId), CancellationToken.None);

        // Assert
        var snapshot = coordinator.GetSnapshot(tenantId, job.JobId);
        snapshot!.Status.Should().Be(ExportJobStatus.Failed);
        snapshot.ErrorMessage.Should().Contain("Elasticsearch unavailable");
    }

    [Fact]
    public async Task ProcessJobAsync_WhenCancelled_MarksJobFailedAndRethrows()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var reader = Substitute.For<IContactsExportReader>();
        reader.CountContactsAsync(tenantId, Arg.Any<CancellationToken>())
            .Returns<Task<long?>>(_ => throw new OperationCanceledException(cts.Token));

        var coordinator = new ExportJobCoordinator();
        var channel = Channel.CreateBounded<ContactsExportWorkItem>(8);
        var worker = new ContactsCsvExportWorker(
            channel.Reader,
            _serviceProvider.GetRequiredService<IServiceScopeFactory>(),
            reader,
            Substitute.For<IExportBlobStorage>(),
            coordinator,
            CreateSigner(),
            NullLogger<ContactsCsvExportWorker>.Instance);

        var job = coordinator.CreateJob(tenantId);

        // Act
        var act = async () => await worker.ProcessJobAsync(new ContactsExportWorkItem(tenantId, job.JobId), cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
        coordinator.GetSnapshot(tenantId, job.JobId)!.Status.Should().Be(ExportJobStatus.Failed);
    }

    [Fact]
    public async Task ExecuteAsync_ProcessesEnqueuedWorkItems()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var reader = Substitute.For<IContactsExportReader>();
        reader.CountContactsAsync(tenantId, Arg.Any<CancellationToken>()).Returns(0L);
        reader.StreamContactBatchesAsync(tenantId, ContactsCsvExportWorker.BatchSize, Arg.Any<CancellationToken>())
            .Returns(ToAsyncEnumerable([]));

        var blobStorage = Substitute.For<IExportBlobStorage>();
        blobStorage.OpenWriteAsync(
                tenantId,
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                ContactsCsvExportWorker.CsvContentType,
                ExportBlobStorage.DefaultRetention,
                Arg.Any<CancellationToken>())
            .Returns(_ => new MemoryStream());

        var coordinator = new ExportJobCoordinator();
        var channel = Channel.CreateBounded<ContactsExportWorkItem>(8);
        using var worker = new ContactsCsvExportWorker(
            channel.Reader,
            _serviceProvider.GetRequiredService<IServiceScopeFactory>(),
            reader,
            blobStorage,
            coordinator,
            CreateSigner(),
            NullLogger<ContactsCsvExportWorker>.Instance);

        var job = coordinator.CreateJob(tenantId);
        await channel.Writer.WriteAsync(new ContactsExportWorkItem(tenantId, job.JobId));
        channel.Writer.Complete();

        // Act
        await worker.StartAsync(CancellationToken.None);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (coordinator.GetSnapshot(tenantId, job.JobId)!.Status != ExportJobStatus.Completed && DateTime.UtcNow < deadline)
        {
            await Task.Delay(25);
        }

        await worker.StopAsync(CancellationToken.None);

        // Assert
        coordinator.GetSnapshot(tenantId, job.JobId)!.Status.Should().Be(ExportJobStatus.Completed);
    }

    [Fact]
    public void CountingWriteStream_SyncWrites_TrackBytesAndUnsupportedOperationsThrow()
    {
        // Arrange
        using var inner = new MemoryStream();
        using var counting = new CountingWriteStream(inner, leaveOpen: true);

        // Act
        counting.Write([1, 2, 3], 0, 3);
        counting.Write(new ReadOnlySpan<byte>([4, 5]));
        counting.WriteByte(6);
        counting.Flush();

        // Assert
        counting.CanWrite.Should().BeTrue();
        counting.CanRead.Should().BeFalse();
        counting.CanSeek.Should().BeFalse();
        counting.BytesWritten.Should().Be(6);
        counting.Position.Should().Be(6);
        inner.Length.Should().Be(6);

        FluentActions.Invoking(() => counting.Length).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => counting.Position = 0).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => counting.Read(new byte[1], 0, 1)).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => counting.Seek(0, SeekOrigin.Begin)).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => counting.SetLength(0)).Should().Throw<NotSupportedException>();
    }

    [Fact]
    public async Task CountingWriteStream_AsyncWrites_TrackBytes()
    {
        // Arrange
        using var inner = new MemoryStream();
        await using var counting = new CountingWriteStream(inner, leaveOpen: true);

        // Act
        await counting.WriteAsync([7, 8], 0, 2);
        await counting.WriteAsync(new ReadOnlyMemory<byte>([9, 10, 11]));
        await counting.FlushAsync();

        // Assert
        counting.BytesWritten.Should().Be(5);
        inner.Length.Should().Be(5);
    }

    private async Task SeedSchemaAsync(Guid tenantId, IEnumerable<CustomFieldDefinition> fields)
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ContactManagementDbContext>();
        dbContext.ContactSchemas.Add(new ContactSchema(tenantId, fields));
        await dbContext.SaveChangesAsync();
    }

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

    private static async IAsyncEnumerable<IReadOnlyList<ContactSearchDocument>> ToAsyncEnumerable(
        IEnumerable<IReadOnlyList<ContactSearchDocument>> batches,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (var batch in batches)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return batch;
        }
    }

    private sealed class NonDisposingMemoryStream(MemoryStream target) : Stream
    {
        public override bool CanRead => target.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => target.Flush();
        public override Task FlushAsync(CancellationToken cancellationToken) => target.FlushAsync(cancellationToken);
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => target.Write(buffer, offset, count);
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            target.WriteAsync(buffer, offset, count, cancellationToken);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            target.WriteAsync(buffer, cancellationToken);
    }
}
