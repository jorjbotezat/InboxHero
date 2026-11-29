using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

using FluentAssertions;

using InboxHero.Shared.Exports;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Configuration;

using NSubstitute;

using Xunit;

namespace InboxHero.Shared.Tests.Exports;

public sealed class ExportEndpointHelpersTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions WebJsonOptions = new(JsonSerializerDefaults.Web);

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

        var json = JsonSerializer.Serialize(snapshot, WebJsonOptions);

        json.Should().Contain("\"status\":\"Completed\"");
        json.Should().Contain("\"jobId\":");
        json.Should().Contain("\"tenantId\":");
        json.Should().Contain("\"processedRows\":");
    }

    [Theory]
    [InlineData("contacts", "contacts.csv", ExportEndpointHelpers.CsvContentType)]
    [InlineData("segments", "vip-segment.CSV", ExportEndpointHelpers.CsvContentType)]
    [InlineData("analytics", "campaign-report.xlsx", ExportEndpointHelpers.ExcelContentType)]
    [InlineData("analytics", "archive.bin", ExportEndpointHelpers.FallbackContentType)]
    public async Task HandleSignedDownloadAsync_WithValidSignature_StreamsFileWithExpectedContentType(
        string area,
        string fileName,
        string expectedContentType)
    {
        var clock = new TestTimeProvider(BaseTime);
        var signer = CreateSigner(clock);
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var (expires, sig) = signer.Sign(area, tenantId, jobId, fileName);

        var blobStorage = Substitute.For<IExportBlobStorage>();
        blobStorage.OpenReadAsync(area, tenantId, jobId, fileName, Arg.Any<CancellationToken>())
            .Returns(new MemoryStream(Encoding.UTF8.GetBytes("payload")));

        var result = await ExportEndpointHelpers.HandleSignedDownloadAsync(
            area,
            jobId,
            tenantId,
            fileName,
            expires,
            sig,
            blobStorage,
            signer,
            CancellationToken.None);

        var fileResult = result.Result.Should().BeOfType<FileStreamHttpResult>().Subject;
        fileResult.ContentType.Should().Be(expectedContentType);
        fileResult.FileDownloadName.Should().Be(fileName);
        await fileResult.FileStream.DisposeAsync();
    }

    [Fact]
    public async Task HandleSignedDownloadAsync_WithDisallowedArea_ReturnsNotFound()
    {
        var signer = CreateSigner(new TestTimeProvider(BaseTime));
        var blobStorage = Substitute.For<IExportBlobStorage>();

        var result = await ExportEndpointHelpers.HandleSignedDownloadAsync(
            "unknown-area",
            Guid.NewGuid(),
            Guid.NewGuid(),
            "file.csv",
            BaseTime.AddMinutes(10).ToUnixTimeSeconds(),
            "sig",
            blobStorage,
            signer,
            CancellationToken.None);

        result.Result.Should().BeOfType<NotFound>();
    }

    [Theory]
    [InlineData("../secret.csv")]
    [InlineData("folder/file.csv")]
    [InlineData("folder\\file.csv")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task HandleSignedDownloadAsync_WithUnsafeFileName_ReturnsBadRequest(string? badFileName)
    {
        var signer = CreateSigner(new TestTimeProvider(BaseTime));
        var blobStorage = Substitute.For<IExportBlobStorage>();

        var result = await ExportEndpointHelpers.HandleSignedDownloadAsync(
            "contacts",
            Guid.NewGuid(),
            Guid.NewGuid(),
            badFileName,
            BaseTime.AddMinutes(10).ToUnixTimeSeconds(),
            "sig",
            blobStorage,
            signer,
            CancellationToken.None);

        result.Result.Should().BeOfType<BadRequest>();
    }

    [Fact]
    public async Task HandleSignedDownloadAsync_WithMissingOrInvalidSignature_ReturnsUnauthorized()
    {
        var clock = new TestTimeProvider(BaseTime);
        var signer = CreateSigner(clock);
        var blobStorage = Substitute.For<IExportBlobStorage>();
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var (expires, _) = signer.Sign("contacts", tenantId, jobId, "contacts.csv");

        var missingParams = await ExportEndpointHelpers.HandleSignedDownloadAsync(
            "contacts", jobId, null, "contacts.csv", expires, "sig", blobStorage, signer, CancellationToken.None);
        var badSig = await ExportEndpointHelpers.HandleSignedDownloadAsync(
            "contacts", jobId, tenantId, "contacts.csv", expires, "forged", blobStorage, signer, CancellationToken.None);
        var wrongArea = await ExportEndpointHelpers.HandleSignedDownloadAsync(
            "segments", jobId, tenantId, "contacts.csv", expires, signer.Sign("contacts", tenantId, jobId, "contacts.csv").Signature, blobStorage, signer, CancellationToken.None);

        missingParams.Result.Should().BeOfType<UnauthorizedHttpResult>();
        badSig.Result.Should().BeOfType<UnauthorizedHttpResult>();
        wrongArea.Result.Should().BeOfType<UnauthorizedHttpResult>();
    }

    [Fact]
    public async Task HandleSignedDownloadAsync_WhenBlobMissing_ReturnsNotFound()
    {
        var clock = new TestTimeProvider(BaseTime);
        var signer = CreateSigner(clock);
        var tenantId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var (expires, sig) = signer.Sign("analytics", tenantId, jobId, "missing.xlsx");

        var blobStorage = Substitute.For<IExportBlobStorage>();
        blobStorage.OpenReadAsync("analytics", tenantId, jobId, "missing.xlsx", Arg.Any<CancellationToken>())
            .Returns((Stream?)null);

        var result = await ExportEndpointHelpers.HandleSignedDownloadAsync(
            "analytics", jobId, tenantId, "missing.xlsx", expires, sig, blobStorage, signer, CancellationToken.None);

        result.Result.Should().BeOfType<NotFound>();
    }

    private static ExportDownloadSigner CreateSigner(TimeProvider clock)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [ExportDownloadSigner.ConfigurationKey] = "unit-test-gateway-export-signing-secret"
            })
            .Build();
        return new ExportDownloadSigner(config, clock);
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
