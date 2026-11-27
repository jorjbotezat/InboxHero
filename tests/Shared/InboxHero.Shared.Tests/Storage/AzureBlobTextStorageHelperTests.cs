using System.Text;

using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

using FluentAssertions;

using InboxHero.Shared.Storage;

using NSubstitute;

using Xunit;

namespace InboxHero.Shared.Tests.Storage;

public sealed class AzureBlobTextStorageHelperTests
{
    [Fact]
    public async Task UploadTextAsync_CreatesContainerAndUploadsUtf8Content()
    {
        var containerClient = Substitute.For<BlobContainerClient>();
        var blobClient = Substitute.For<BlobClient>();
        containerClient.GetBlobClient("templates/a.html").Returns(blobClient);

        string? capturedContent = null;
        BlobUploadOptions? capturedOptions = null;
        blobClient
            .UploadAsync(Arg.Any<Stream>(), Arg.Any<BlobUploadOptions>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                using var reader = new StreamReader(callInfo.Arg<Stream>(), Encoding.UTF8, leaveOpen: true);
                capturedContent = reader.ReadToEnd();
                capturedOptions = callInfo.Arg<BlobUploadOptions>();
                return Task.FromResult(Substitute.For<Response<BlobContentInfo>>());
            });

        await AzureBlobTextStorageHelper.UploadTextAsync(
            containerClient, "templates/a.html", "<h1>Hello</h1>", "text/html", CancellationToken.None);

        await containerClient.Received(1).CreateIfNotExistsAsync(
            PublicAccessType.None, cancellationToken: Arg.Any<CancellationToken>());
        capturedContent.Should().Be("<h1>Hello</h1>");
        capturedOptions?.HttpHeaders?.ContentType.Should().Be("text/html");
    }

    [Fact]
    public async Task DownloadTextOrNullAsync_ReturnsNull_WhenBlobDoesNotExist()
    {
        var containerClient = Substitute.For<BlobContainerClient>();
        var blobClient = Substitute.For<BlobClient>();
        containerClient.GetBlobClient("missing.html").Returns(blobClient);
        blobClient.ExistsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Response.FromValue(false, Substitute.For<Response>())));

        var result = await AzureBlobTextStorageHelper.DownloadTextOrNullAsync(
            containerClient, "missing.html", CancellationToken.None);

        result.Should().BeNull();
    }

    [Fact]
    public async Task DownloadTextOrNullAsync_ReturnsText_WhenBlobExists()
    {
        var containerClient = Substitute.For<BlobContainerClient>();
        var blobClient = Substitute.For<BlobClient>();
        containerClient.GetBlobClient("exists.html").Returns(blobClient);
        blobClient.ExistsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Response.FromValue(true, Substitute.For<Response>())));

        var downloadResult = BlobsModelFactory.BlobDownloadResult(content: BinaryData.FromString("<p>Hi</p>"));
        blobClient.DownloadContentAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Response.FromValue(downloadResult, Substitute.For<Response>())));

        var result = await AzureBlobTextStorageHelper.DownloadTextOrNullAsync(
            containerClient, "exists.html", CancellationToken.None);

        result.Should().Be("<p>Hi</p>");
    }

    [Fact]
    public async Task DeleteByPrefixAsync_DeletesAllMatchingBlobs_AndReturnsNames()
    {
        var containerClient = Substitute.For<BlobContainerClient>();
        var items = new[]
        {
            BlobsModelFactory.BlobItem(name: "catalog/1/template.html"),
            BlobsModelFactory.BlobItem(name: "catalog/1/template.json")
        };
        var page = Page<BlobItem>.FromValues(items, continuationToken: null, Substitute.For<Response>());
        containerClient
            .GetBlobsAsync(BlobTraits.None, BlobStates.None, "catalog/1/", Arg.Any<CancellationToken>())
            .Returns(AsyncPageable<BlobItem>.FromPages([page]));

        var deleted = await AzureBlobTextStorageHelper.DeleteByPrefixAsync(
            containerClient, "catalog/1/", CancellationToken.None);

        deleted.Should().Equal("catalog/1/template.html", "catalog/1/template.json");
        await containerClient.Received(1).DeleteBlobIfExistsAsync("catalog/1/template.html", cancellationToken: Arg.Any<CancellationToken>());
        await containerClient.Received(1).DeleteBlobIfExistsAsync("catalog/1/template.json", cancellationToken: Arg.Any<CancellationToken>());
    }
}
